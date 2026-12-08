using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ResumeMaker.Application.DTOs.Integrations;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.Services;

public sealed class OAuthIntegrationService(
    AppDbContext dbContext,
    IOAuthProviderClient providerClient,
    ITokenProtector tokenProtector,
    IOptions<OAuthIntegrationsOptions> options,
    TimeProvider timeProvider,
    IActivityLogService? activityLogService = null) : IOAuthIntegrationService
{
    private static readonly IntegrationProvider[] AllProviders =
    [
        IntegrationProvider.LinkedIn,
        IntegrationProvider.GoogleDrive
    ];

    private readonly OAuthIntegrationsOptions _options = options.Value;

    public bool TryParseProvider(string? slug, out IntegrationProvider provider)
    {
        switch (slug?.Trim().ToLowerInvariant())
        {
            case "linkedin":
                provider = IntegrationProvider.LinkedIn;
                return true;
            case "google-drive":
            case "googledrive":
                provider = IntegrationProvider.GoogleDrive;
                return true;
            default:
                provider = default;
                return false;
        }
    }

    public string ToSlug(IntegrationProvider provider) => provider switch
    {
        IntegrationProvider.LinkedIn => "linkedin",
        IntegrationProvider.GoogleDrive => "google-drive",
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null)
    };

    public async Task<IReadOnlyList<AdminIntegrationStatusDto>> GetAdminIntegrationsAsync(
        CancellationToken cancellationToken = default)
    {
        var configs = await dbContext.IntegrationConfigs
            .AsNoTracking()
            .ToDictionaryAsync(x => x.Provider, cancellationToken);

        var activeAdminGrants = await dbContext.IntegrationTokens
            .AsNoTracking()
            .Where(t => t.ConnectedByAdminId != null && t.UserId == null && t.RevokedAt == null && t.Status == "Active")
            .GroupBy(t => t.Provider)
            .Select(g => new { Provider = g.Key, ConnectedAt = g.Max(t => t.ConnectedAt) })
            .ToDictionaryAsync(x => x.Provider, x => x.ConnectedAt, cancellationToken);

        var result = new List<AdminIntegrationStatusDto>(AllProviders.Length);
        foreach (var provider in AllProviders)
        {
            configs.TryGetValue(provider, out var cfg);
            var hasGrant = activeAdminGrants.TryGetValue(provider, out var grantConnectedAt);
            var enabled = cfg?.IsEnabled ?? false;
            var connected = enabled && hasGrant;
            var status = cfg?.Status ?? (connected ? "Connected" : "Disconnected");

            result.Add(new AdminIntegrationStatusDto(
                provider.ToString(),
                connected,
                enabled,
                cfg?.ConnectedAt ?? (hasGrant ? grantConnectedAt : null),
                cfg?.LastCheckedAt,
                status));
        }

        return result;
    }

    public async Task<IReadOnlyList<UserIntegrationStatusDto>> GetUserIntegrationsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var configs = await dbContext.IntegrationConfigs
            .AsNoTracking()
            .ToDictionaryAsync(x => x.Provider, cancellationToken);

        var userTokens = await dbContext.IntegrationTokens
            .AsNoTracking()
            .Where(t => t.UserId == userId && t.ConnectedByAdminId == null && t.RevokedAt == null)
            .OrderByDescending(t => t.ConnectedAt)
            .ToListAsync(cancellationToken);

        var result = new List<UserIntegrationStatusDto>(AllProviders.Length);
        foreach (var provider in AllProviders)
        {
            configs.TryGetValue(provider, out var cfg);
            var enabled = cfg?.IsEnabled ?? false;
            var token = userTokens.FirstOrDefault(t => t.Provider == provider);
            var connected = enabled && token is not null && token.Status == "Active";
            var status = !enabled
                ? "Disabled"
                : token?.Status ?? "Disconnected";

            result.Add(new UserIntegrationStatusDto(
                provider.ToString(),
                connected,
                enabled,
                token?.ConnectedAt,
                status));
        }

        return result;
    }

    public async Task<StartOAuthConnectResult> StartConnectAsync(
        Guid actorId,
        string actorRole,
        IntegrationProvider provider,
        string? redirectPath,
        CancellationToken cancellationToken = default)
    {
        var isAdmin = string.Equals(actorRole, "Admin", StringComparison.Ordinal);
        if (!isAdmin)
        {
            var cfg = await dbContext.IntegrationConfigs
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Provider == provider, cancellationToken);

            if (cfg is null || !cfg.IsEnabled)
            {
                throw new IntegrationConflictException(
                    "INTEGRATION_DISABLED",
                    $"{provider} integration is disabled by administrator.");
            }
        }

        var safeRedirectPath = ValidateRedirectPath(redirectPath, isAdmin);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var ttlMinutes = _options.StateTtlMinutes > 0 ? _options.StateTtlMinutes : 10;
        var expiresAt = now.AddMinutes(ttlMinutes);

        var rawState = GenerateUrlSafeToken(32);
        var sessionBindingToken = GenerateUrlSafeToken(32);
        var codeVerifier = GenerateUrlSafeToken(48);
        var codeChallenge = ComputeS256Challenge(codeVerifier);

        dbContext.OAuthStates.Add(new OAuthState
        {
            Id = Guid.NewGuid(),
            StateHash = ComputeSha256Hex(rawState),
            ActorId = actorId,
            ActorRole = isAdmin ? "Admin" : "User",
            Provider = provider,
            SessionBindingHash = ComputeSha256Hex(sessionBindingToken),
            PkceVerifierEncrypted = tokenProtector.Protect(codeVerifier),
            RedirectPath = safeRedirectPath,
            CreatedAt = now,
            ExpiresAt = expiresAt
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        var authUrl = providerClient.BuildAuthorizationUrl(provider, isAdmin, rawState, codeChallenge);
        return new StartOAuthConnectResult(authUrl, sessionBindingToken, expiresAt);
    }

    public async Task<OAuthCallbackResult> HandleCallbackAsync(
        IntegrationProvider provider,
        string expectedActorRole,
        string? code,
        string? state,
        string? error,
        string? sessionBindingToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(state) || string.IsNullOrWhiteSpace(sessionBindingToken))
            throw new OAuthStateValidationException("OAUTH_STATE_INVALID", "OAuth state або прив'язка сесії відсутні.");

        var stateHash = ComputeSha256Hex(state);
        var oauthState = await dbContext.OAuthStates
            .FirstOrDefaultAsync(s => s.StateHash == stateHash, cancellationToken);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (oauthState is null ||
            oauthState.ConsumedAt is not null ||
            oauthState.ExpiresAt <= now ||
            oauthState.Provider != provider ||
            !string.Equals(oauthState.ActorRole, expectedActorRole, StringComparison.Ordinal))
        {
            throw new OAuthStateValidationException("OAUTH_STATE_INVALID", "OAuth state недійсний, прострочений або вже використаний.");
        }

        var expectedSessionHash = ComputeSha256Hex(sessionBindingToken);
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(oauthState.SessionBindingHash),
                Encoding.UTF8.GetBytes(expectedSessionHash)))
        {
            throw new OAuthStateValidationException("OAUTH_SESSION_MISMATCH", "Сесія OAuth-запиту не збігається.");
        }

        // Mark state single-use before external exchange so callbacks cannot be replayed.
        oauthState.ConsumedAt = now;
        await dbContext.SaveChangesAsync(cancellationToken);

        var slug = ToSlug(provider);
        var frontendBase = _options.FrontendBaseUrl.TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(error))
        {
            var result = string.Equals(error, "access_denied", StringComparison.OrdinalIgnoreCase)
                ? "denied"
                : "error";
            return new OAuthCallbackResult(
                false,
                $"{frontendBase}{oauthState.RedirectPath}?provider={slug}&result={result}",
                result,
                result == "denied" ? "OAUTH_ACCESS_DENIED" : "OAUTH_PROVIDER_ERROR");
        }

        if (string.IsNullOrWhiteSpace(code))
            throw new OAuthStateValidationException("OAUTH_CODE_MISSING", "Відсутній код авторизації.");

        var isAdmin = string.Equals(expectedActorRole, "Admin", StringComparison.Ordinal);
        if (!isAdmin)
        {
            var cfg = await dbContext.IntegrationConfigs
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Provider == provider, cancellationToken);
            if (cfg is null || !cfg.IsEnabled)
                throw new IntegrationConflictException("INTEGRATION_DISABLED", $"{provider} integration is disabled.");
        }

        var codeVerifier = tokenProtector.Unprotect(oauthState.PkceVerifierEncrypted);
        var exchanged = await providerClient.ExchangeCodeAsync(provider, isAdmin, code, codeVerifier, cancellationToken);

        await SaveGrantAsync(oauthState.ActorId, isAdmin, provider, exchanged, now, cancellationToken);

        if (activityLogService is not null)
        {
            await activityLogService.PublishAsync(
                "IntegrationConnected",
                oauthState.ActorId,
                oauthState.ActorRole,
                new Dictionary<string, string?>
                {
                    ["provider"] = slug,
                    ["status"] = "Connected"
                },
                cancellationToken: cancellationToken);
        }

        return new OAuthCallbackResult(
            true,
            $"{frontendBase}{oauthState.RedirectPath}?provider={slug}&result=connected",
            "connected");
    }

    public async Task DisconnectAdminAsync(
        Guid adminId,
        IntegrationProvider provider,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var cfg = await dbContext.IntegrationConfigs
            .FirstOrDefaultAsync(x => x.Provider == provider, cancellationToken);

        var activeTokens = await dbContext.IntegrationTokens
            .Where(t => t.Provider == provider && t.RevokedAt == null)
            .ToListAsync(cancellationToken);

        if ((cfg is null || !cfg.IsEnabled) && activeTokens.Count == 0)
            return;

        if (cfg is null)
        {
            cfg = CreateDefaultConfig(provider, now);
            dbContext.IntegrationConfigs.Add(cfg);
        }

        cfg.IsEnabled = false;
        cfg.Status = "Disabled";
        cfg.LastErrorCode = null;
        cfg.LastCheckedAt = now;
        cfg.UpdatedAt = now;

        var tokensToRevoke = new List<(IntegrationToken Entity, string TokenValue)>();
        foreach (var token in activeTokens)
        {
            if (!string.IsNullOrWhiteSpace(token.AccessTokenEncrypted))
                tokensToRevoke.Add((token, TryUnprotect(token.AccessTokenEncrypted)));

            token.RevokedAt = now;
            token.Status = "Revoked";
            token.ConcurrencyToken = Guid.NewGuid();
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var anyRemoteFailure = false;
        foreach (var (entity, plainToken) in tokensToRevoke)
        {
            if (string.IsNullOrWhiteSpace(plainToken))
                continue;

            var revokedRemotely = await providerClient.RevokeTokenAsync(provider, plainToken, cancellationToken);
            if (!revokedRemotely)
            {
                entity.RevocationPending = true;
                anyRemoteFailure = true;
            }
        }

        if (anyRemoteFailure)
        {
            cfg.LastErrorCode = "REMOTE_REVOKE_PENDING";
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        if (activityLogService is not null)
        {
            await activityLogService.PublishAsync(
                "IntegrationDisconnected",
                adminId,
                "Admin",
                new Dictionary<string, string?>
                {
                    ["provider"] = ToSlug(provider),
                    ["status"] = "Disabled"
                },
                cancellationToken: cancellationToken);
        }
    }

    public async Task DisconnectUserAsync(
        Guid userId,
        IntegrationProvider provider,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var activeTokens = await dbContext.IntegrationTokens
            .Where(t => t.Provider == provider && t.UserId == userId && t.ConnectedByAdminId == null && t.RevokedAt == null)
            .ToListAsync(cancellationToken);

        if (activeTokens.Count == 0)
            return;

        var plainTokens = activeTokens
            .Select(t => (Entity: t, Token: TryUnprotect(t.AccessTokenEncrypted)))
            .ToList();

        foreach (var token in activeTokens)
        {
            token.RevokedAt = now;
            token.Status = "Revoked";
            token.ConcurrencyToken = Guid.NewGuid();
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var (entity, plainToken) in plainTokens)
        {
            if (!string.IsNullOrWhiteSpace(plainToken) &&
                !await providerClient.RevokeTokenAsync(provider, plainToken, cancellationToken))
            {
                entity.RevocationPending = true;
            }
        }

        if (activeTokens.Any(t => t.RevocationPending))
            await dbContext.SaveChangesAsync(cancellationToken);

        if (activityLogService is not null)
        {
            await activityLogService.PublishAsync(
                "IntegrationDisconnected",
                userId,
                "User",
                new Dictionary<string, string?>
                {
                    ["provider"] = ToSlug(provider),
                    ["status"] = "Revoked"
                },
                cancellationToken: cancellationToken);
        }
    }

    public async Task<(IntegrationToken Token, string AccessToken)> GetValidUserAccessTokenAsync(
        Guid userId,
        IntegrationProvider provider,
        CancellationToken cancellationToken = default)
    {
        var cfg = await dbContext.IntegrationConfigs
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Provider == provider, cancellationToken);

        if (cfg is null || !cfg.IsEnabled)
        {
            throw new IntegrationConflictException(
                "INTEGRATION_DISABLED",
                $"{provider} integration is currently disabled.");
        }

        var token = await dbContext.IntegrationTokens
            .Where(t => t.Provider == provider && t.UserId == userId && t.ConnectedByAdminId == null && t.RevokedAt == null)
            .OrderByDescending(t => t.ConnectedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (token is null || token.Status != "Active")
        {
            throw new IntegrationConflictException(
                "INTEGRATION_RECONNECT_REQUIRED",
                $"Потрібно підключити або оновити дозвіл {provider}.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (token.ExpiresAt > now.AddSeconds(30))
        {
            return (token, tokenProtector.Unprotect(token.AccessTokenEncrypted));
        }

        if (string.IsNullOrWhiteSpace(token.RefreshTokenEncrypted))
        {
            token.Status = "ReconnectRequired";
            token.ConcurrencyToken = Guid.NewGuid();
            await dbContext.SaveChangesAsync(cancellationToken);
            throw new IntegrationConflictException(
                "INTEGRATION_RECONNECT_REQUIRED",
                $"Термін дії токена {provider} завершився. Підключіть інтеграцію повторно.");
        }

        try
        {
            var refreshToken = tokenProtector.Unprotect(token.RefreshTokenEncrypted);
            var refreshed = await providerClient.RefreshAccessTokenAsync(provider, refreshToken, cancellationToken);

            token.AccessTokenEncrypted = tokenProtector.Protect(refreshed.AccessToken);
            if (!string.IsNullOrWhiteSpace(refreshed.RefreshToken))
                token.RefreshTokenEncrypted = tokenProtector.Protect(refreshed.RefreshToken);
            token.ExpiresAt = refreshed.ExpiresAt;
            token.Scope = refreshed.Scope;
            token.Status = "Active";
            token.ConcurrencyToken = Guid.NewGuid();

            await dbContext.SaveChangesAsync(cancellationToken);
            return (token, refreshed.AccessToken);
        }
        catch (OAuthInvalidGrantException)
        {
            token.Status = "ReconnectRequired";
            token.ConcurrencyToken = Guid.NewGuid();
            await dbContext.SaveChangesAsync(cancellationToken);
            throw new IntegrationConflictException(
                "INTEGRATION_RECONNECT_REQUIRED",
                $"Доступ {provider} відкликано або недійсний. Потрібна повторна авторизація.");
        }
    }

    private async Task SaveGrantAsync(
        Guid actorId,
        bool isAdmin,
        IntegrationProvider provider,
        OAuthTokenExchangeResult exchanged,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var previousTokens = await dbContext.IntegrationTokens
            .Where(t => t.Provider == provider &&
                        (isAdmin
                            ? t.ConnectedByAdminId != null && t.UserId == null
                            : t.UserId == actorId && t.ConnectedByAdminId == null))
            .OrderByDescending(t => t.ConnectedAt)
            .ToListAsync(cancellationToken);

        var preservedRefreshToken = previousTokens
            .FirstOrDefault(t => string.Equals(t.SubjectId, exchanged.SubjectId, StringComparison.Ordinal) &&
                                 !string.IsNullOrWhiteSpace(t.RefreshTokenEncrypted))
            ?.RefreshTokenEncrypted;

        foreach (var prev in previousTokens.Where(t => t.RevokedAt == null))
        {
            prev.RevokedAt = now;
            prev.Status = "Revoked";
            prev.ConcurrencyToken = Guid.NewGuid();
        }

        var refreshEncrypted = !string.IsNullOrWhiteSpace(exchanged.RefreshToken)
            ? tokenProtector.Protect(exchanged.RefreshToken)
            : preservedRefreshToken;

        dbContext.IntegrationTokens.Add(new IntegrationToken
        {
            Id = Guid.NewGuid(),
            Provider = provider,
            Scope = exchanged.Scope,
            AccessTokenEncrypted = tokenProtector.Protect(exchanged.AccessToken),
            RefreshTokenEncrypted = refreshEncrypted,
            ExpiresAt = exchanged.ExpiresAt,
            ConnectedByAdminId = isAdmin ? actorId : null,
            UserId = isAdmin ? null : actorId,
            SubjectId = exchanged.SubjectId,
            ConnectedAt = now,
            Status = "Active",
            ConcurrencyToken = Guid.NewGuid()
        });

        if (isAdmin)
        {
            var cfg = await dbContext.IntegrationConfigs
                .FirstOrDefaultAsync(x => x.Provider == provider, cancellationToken);
            if (cfg is null)
            {
                cfg = CreateDefaultConfig(provider, now);
                dbContext.IntegrationConfigs.Add(cfg);
            }

            var providerOpts = provider == IntegrationProvider.LinkedIn ? _options.LinkedIn : _options.GoogleDrive;
            cfg.IsEnabled = true;
            cfg.ClientId = providerOpts.ClientId;
            cfg.ClientSecretReference = $"Integrations:{provider}:ClientSecret";
            cfg.AllowedScopes = exchanged.Scope;
            cfg.ConnectedByAdminId = actorId;
            cfg.ConnectedAt ??= now;
            cfg.LastCheckedAt = now;
            cfg.Status = "Connected";
            cfg.LastErrorCode = null;
            cfg.UpdatedAt = now;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private IntegrationConfig CreateDefaultConfig(IntegrationProvider provider, DateTime now)
    {
        var opts = provider == IntegrationProvider.LinkedIn ? _options.LinkedIn : _options.GoogleDrive;
        return new IntegrationConfig
        {
            Provider = provider,
            IsEnabled = false,
            ClientId = opts.ClientId,
            ClientSecretReference = $"Integrations:{provider}:ClientSecret",
            AllowedScopes = opts.Scopes,
            Status = "Disconnected",
            UpdatedAt = now
        };
    }

    private string ValidateRedirectPath(string? redirectPath, bool isAdmin)
    {
        var fallback = isAdmin ? "/admin/integrations" : "/dashboard/integrations";
        if (string.IsNullOrWhiteSpace(redirectPath))
            return fallback;

        var trimmed = redirectPath.Trim();
        if (!trimmed.StartsWith('/') ||
            trimmed.StartsWith("//", StringComparison.Ordinal) ||
            trimmed.Contains('\\') ||
            trimmed.Contains("://", StringComparison.Ordinal))
        {
            throw new OAuthStateValidationException("INVALID_REDIRECT_PATH", "Недозволений маршрут перенаправлення.");
        }

        var pathOnly = trimmed.Split('?', '#')[0];
        var allowed = _options.AllowedRedirectPaths.Any(prefix =>
            pathOnly.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
            pathOnly.StartsWith(prefix.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase));

        if (!allowed)
            throw new OAuthStateValidationException("INVALID_REDIRECT_PATH", "Маршрут перенаправлення не входить до списку дозволених.");

        return pathOnly;
    }

    private string TryUnprotect(string cipherText)
    {
        try
        {
            return tokenProtector.Unprotect(cipherText);
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string GenerateUrlSafeToken(int byteCount) =>
        Base64UrlEncode(RandomNumberGenerator.GetBytes(byteCount));

    private static string ComputeS256Challenge(string codeVerifier) =>
        Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

    private static string ComputeSha256Hex(string input) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
