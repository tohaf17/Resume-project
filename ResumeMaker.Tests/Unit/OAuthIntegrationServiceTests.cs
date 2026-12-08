using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using ResumeMaker.Application.DTOs.Integrations;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Services;
using ResumeMaker.Tests.Support;
using Xunit;

namespace ResumeMaker.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class OAuthIntegrationServiceTests : IDisposable
{
    private readonly AppDbContext _db = TestDb.CreateInMemory();
    private readonly Mock<IOAuthProviderClient> _provider = new();
    private readonly Mock<IActivityLogService> _activity = new();
    private readonly ITokenProtector _protector = TestDb.CreateTokenProtector();
    private readonly MutableTimeProvider _time = new();
    private readonly OAuthIntegrationService _service;
    private readonly Guid _adminId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();

    public OAuthIntegrationServiceTests()
    {
        _provider
            .Setup(p => p.BuildAuthorizationUrl(It.IsAny<IntegrationProvider>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns((IntegrationProvider _, bool _, string state, string challenge) => $"https://provider.test/auth?state={state}&code_challenge={challenge}");
        _activity
            .Setup(a => a.PublishAsync(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        _service = new OAuthIntegrationService(_db, _provider.Object, _protector, Options.Create(new OAuthIntegrationsOptions()), _time, _activity.Object);
    }

    public void Dispose() => _db.Dispose();

    private static string StateFrom(string url) =>
        Uri.UnescapeDataString(url.Split("state=")[1].Split('&')[0]);

    private void EnableProvider(IntegrationProvider provider, bool enabled = true)
    {
        _db.IntegrationConfigs.Add(new IntegrationConfig
        {
            Provider = provider,
            IsEnabled = enabled,
            Status = enabled ? "Connected" : "Disabled",
            UpdatedAt = _time.GetUtcNow().UtcDateTime
        });
        _db.SaveChanges();
    }

    private void SetupExchange(string access = "access-plain", string? refresh = "refresh-plain", string subject = "subject-1") =>
        _provider
            .Setup(p => p.ExchangeCodeAsync(It.IsAny<IntegrationProvider>(), It.IsAny<bool>(), "good-code", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OAuthTokenExchangeResult(access, refresh, _time.GetUtcNow().UtcDateTime.AddHours(1), "scope-a", subject));

    private IntegrationToken AddUserToken(IntegrationProvider provider, DateTime expiresAt, string? refreshPlain = "r", string status = "Active", Guid? userId = null)
    {
        var token = new IntegrationToken
        {
            Id = Guid.NewGuid(),
            Provider = provider,
            UserId = userId ?? _userId,
            AccessTokenEncrypted = _protector.Protect("user-access"),
            RefreshTokenEncrypted = refreshPlain is null ? null : _protector.Protect(refreshPlain),
            ExpiresAt = expiresAt,
            ConnectedAt = _time.GetUtcNow().UtcDateTime,
            Status = status,
            SubjectId = "s"
        };
        _db.IntegrationTokens.Add(token);
        _db.SaveChanges();
        return token;
    }

    [Theory]
    [InlineData("linkedin", IntegrationProvider.LinkedIn)]
    [InlineData("LinkedIn", IntegrationProvider.LinkedIn)]
    [InlineData("google-drive", IntegrationProvider.GoogleDrive)]
    [InlineData("GoogleDrive", IntegrationProvider.GoogleDrive)]
    public void TryParseProvider_AcceptsKnownSlugsCaseInsensitive(string slug, IntegrationProvider expected)
    {
        Assert.True(_service.TryParseProvider(slug, out var provider));
        Assert.Equal(expected, provider);
        Assert.Equal(expected == IntegrationProvider.LinkedIn ? "linkedin" : "google-drive", _service.ToSlug(provider));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("github")]
    public void TryParseProvider_RejectsUnknown(string? slug) =>
        Assert.False(_service.TryParseProvider(slug, out _));

    [Fact]
    public async Task GetAdminIntegrations_ReturnsBothProvidersWithoutSecrets()
    {
        EnableProvider(IntegrationProvider.LinkedIn);
        _db.IntegrationTokens.Add(new IntegrationToken
        {
            Id = Guid.NewGuid(),
            Provider = IntegrationProvider.LinkedIn,
            ConnectedByAdminId = _adminId,
            AccessTokenEncrypted = "enc",
            ExpiresAt = DateTime.UtcNow.AddHours(1),
            ConnectedAt = DateTime.UtcNow,
            Status = "Active",
            SubjectId = "s"
        });
        await _db.SaveChangesAsync();

        var result = await _service.GetAdminIntegrationsAsync();

        Assert.Equal(2, result.Count);
        var linkedIn = result.Single(r => r.Provider == "LinkedIn");
        Assert.True(linkedIn.Connected);
        Assert.True(linkedIn.Enabled);
        var drive = result.Single(r => r.Provider == "GoogleDrive");
        Assert.False(drive.Connected);
        Assert.False(drive.Enabled);
        Assert.Equal("Disconnected", drive.Status);
        Assert.DoesNotContain("enc", System.Text.Json.JsonSerializer.Serialize(result));
    }

    [Fact]
    public async Task StartConnect_PersistsHashedSingleUseStateWithEncryptedVerifier()
    {
        var result = await _service.StartConnectAsync(_adminId, "Admin", IntegrationProvider.LinkedIn, null);

        var rawState = StateFrom(result.AuthorizationUrl);
        var state = await _db.OAuthStates.SingleAsync();
        Assert.NotEqual(rawState, state.StateHash);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawState))).ToLowerInvariant(), state.StateHash);
        Assert.Equal("Admin", state.ActorRole);
        Assert.Equal("/admin/integrations", state.RedirectPath);
        Assert.Equal(_time.GetUtcNow().UtcDateTime.AddMinutes(10), state.ExpiresAt);
        Assert.Null(state.ConsumedAt);

        // PKCE: challenge = base64url(SHA256(verifier))
        var verifier = _protector.Unprotect(state.PkceVerifierEncrypted);
        var expectedChallenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Contains($"code_challenge={expectedChallenge}", result.AuthorizationUrl);
        Assert.NotEqual(verifier, state.PkceVerifierEncrypted);
        Assert.False(string.IsNullOrWhiteSpace(result.SessionBindingToken));
    }

    [Fact]
    public async Task StartConnect_UserWhenProviderDisabled_ThrowsIntegrationDisabled()
    {
        EnableProvider(IntegrationProvider.LinkedIn, enabled: false);

        var ex = await Assert.ThrowsAsync<IntegrationConflictException>(() =>
            _service.StartConnectAsync(_userId, "User", IntegrationProvider.LinkedIn, null));
        Assert.Equal("INTEGRATION_DISABLED", ex.ErrorCode);
    }

    [Theory]
    [InlineData("https://evil.example/steal")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("javascript://alert(1)")]
    [InlineData("/not-allowlisted")]
    [InlineData("admin/integrations")]
    public async Task StartConnect_RejectsOpenRedirectTargets(string redirect)
    {
        var ex = await Assert.ThrowsAsync<OAuthStateValidationException>(() =>
            _service.StartConnectAsync(_adminId, "Admin", IntegrationProvider.LinkedIn, redirect));
        Assert.Equal("INVALID_REDIRECT_PATH", ex.ErrorCode);
        Assert.Empty(_db.OAuthStates);
    }

    [Fact]
    public async Task StartConnect_AllowsNestedAllowlistedPathAndStripsQuery()
    {
        EnableProvider(IntegrationProvider.GoogleDrive);
        await _service.StartConnectAsync(_userId, "User", IntegrationProvider.GoogleDrive, "/editor/123?x=1");
        Assert.Equal("/editor/123", (await _db.OAuthStates.SingleAsync()).RedirectPath);
    }

    [Fact]
    public async Task AdminCallback_Success_StoresEncryptedAdminGrantEnablesConfigAndLogsWithoutTokens()
    {
        SetupExchange();
        var start = await _service.StartConnectAsync(_adminId, "Admin", IntegrationProvider.LinkedIn, null);

        var result = await _service.HandleCallbackAsync(IntegrationProvider.LinkedIn, "Admin", "good-code", StateFrom(start.AuthorizationUrl), null, start.SessionBindingToken);

        Assert.True(result.Success);
        Assert.Equal("http://localhost:3000/admin/integrations?provider=linkedin&result=connected", result.RedirectUrl);
        Assert.DoesNotContain("access-plain", result.RedirectUrl);

        var token = await _db.IntegrationTokens.SingleAsync();
        Assert.Equal(_adminId, token.ConnectedByAdminId);
        Assert.Null(token.UserId);
        Assert.NotEqual("access-plain", token.AccessTokenEncrypted);
        Assert.Equal("access-plain", _protector.Unprotect(token.AccessTokenEncrypted));

        var cfg = await _db.IntegrationConfigs.SingleAsync();
        Assert.True(cfg.IsEnabled);
        Assert.Equal("Connected", cfg.Status);
        Assert.Equal("Integrations:LinkedIn:ClientSecret", cfg.ClientSecretReference);

        Assert.NotNull((await _db.OAuthStates.SingleAsync()).ConsumedAt);
        _activity.Verify(a => a.PublishAsync("IntegrationConnected", _adminId, "Admin",
            It.Is<IReadOnlyDictionary<string, string?>>(d => d["provider"] == "linkedin" && !d.Values.Contains("access-plain")),
            null, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Callback_ReplayedState_IsRejected()
    {
        SetupExchange();
        var start = await _service.StartConnectAsync(_adminId, "Admin", IntegrationProvider.LinkedIn, null);
        var state = StateFrom(start.AuthorizationUrl);
        await _service.HandleCallbackAsync(IntegrationProvider.LinkedIn, "Admin", "good-code", state, null, start.SessionBindingToken);

        var ex = await Assert.ThrowsAsync<OAuthStateValidationException>(() =>
            _service.HandleCallbackAsync(IntegrationProvider.LinkedIn, "Admin", "good-code", state, null, start.SessionBindingToken));
        Assert.Equal("OAUTH_STATE_INVALID", ex.ErrorCode);
        Assert.Single(_db.IntegrationTokens);
    }

    [Fact]
    public async Task Callback_ExpiredState_IsRejected()
    {
        var start = await _service.StartConnectAsync(_adminId, "Admin", IntegrationProvider.LinkedIn, null);
        _time.Advance(TimeSpan.FromMinutes(11));

        await Assert.ThrowsAsync<OAuthStateValidationException>(() =>
            _service.HandleCallbackAsync(IntegrationProvider.LinkedIn, "Admin", "good-code", StateFrom(start.AuthorizationUrl), null, start.SessionBindingToken));
        _provider.Verify(p => p.ExchangeCodeAsync(It.IsAny<IntegrationProvider>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Callback_MismatchedProviderOrRole_IsRejected()
    {
        var start = await _service.StartConnectAsync(_adminId, "Admin", IntegrationProvider.LinkedIn, null);
        var state = StateFrom(start.AuthorizationUrl);

        await Assert.ThrowsAsync<OAuthStateValidationException>(() =>
            _service.HandleCallbackAsync(IntegrationProvider.GoogleDrive, "Admin", "good-code", state, null, start.SessionBindingToken));
        await Assert.ThrowsAsync<OAuthStateValidationException>(() =>
            _service.HandleCallbackAsync(IntegrationProvider.LinkedIn, "User", "good-code", state, null, start.SessionBindingToken));
    }

    [Theory]
    [InlineData("wrong-binding")]
    [InlineData(null)]
    public async Task Callback_SessionBindingMismatch_IsRejected(string? binding)
    {
        var start = await _service.StartConnectAsync(_adminId, "Admin", IntegrationProvider.LinkedIn, null);

        await Assert.ThrowsAsync<OAuthStateValidationException>(() =>
            _service.HandleCallbackAsync(IntegrationProvider.LinkedIn, "Admin", "good-code", StateFrom(start.AuthorizationUrl), null, binding));
        Assert.Empty(_db.IntegrationTokens);
    }

    [Fact]
    public async Task Callback_UnknownState_IsRejected() =>
        await Assert.ThrowsAsync<OAuthStateValidationException>(() =>
            _service.HandleCallbackAsync(IntegrationProvider.LinkedIn, "Admin", "c", "never-issued", null, "binding"));

    [Theory]
    [InlineData("access_denied", "denied", "OAUTH_ACCESS_DENIED")]
    [InlineData("server_error", "error", "OAUTH_PROVIDER_ERROR")]
    public async Task Callback_ProviderError_RedirectsWithoutStoringTokens(string error, string expectedResult, string expectedCode)
    {
        var start = await _service.StartConnectAsync(_adminId, "Admin", IntegrationProvider.GoogleDrive, null);

        var result = await _service.HandleCallbackAsync(IntegrationProvider.GoogleDrive, "Admin", null, StateFrom(start.AuthorizationUrl), error, start.SessionBindingToken);

        Assert.False(result.Success);
        Assert.Equal(expectedCode, result.ErrorCode);
        Assert.EndsWith($"?provider=google-drive&result={expectedResult}", result.RedirectUrl);
        Assert.Empty(_db.IntegrationTokens);
    }

    [Fact]
    public async Task Callback_MissingCode_IsRejected()
    {
        var start = await _service.StartConnectAsync(_adminId, "Admin", IntegrationProvider.LinkedIn, null);
        var ex = await Assert.ThrowsAsync<OAuthStateValidationException>(() =>
            _service.HandleCallbackAsync(IntegrationProvider.LinkedIn, "Admin", null, StateFrom(start.AuthorizationUrl), null, start.SessionBindingToken));
        Assert.Equal("OAUTH_CODE_MISSING", ex.ErrorCode);
    }

    [Fact]
    public async Task UserCallback_WhenProviderDisabledMeanwhile_IsRejected()
    {
        EnableProvider(IntegrationProvider.LinkedIn);
        var start = await _service.StartConnectAsync(_userId, "User", IntegrationProvider.LinkedIn, null);
        (await _db.IntegrationConfigs.SingleAsync()).IsEnabled = false;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<IntegrationConflictException>(() =>
            _service.HandleCallbackAsync(IntegrationProvider.LinkedIn, "User", "good-code", StateFrom(start.AuthorizationUrl), null, start.SessionBindingToken));
    }

    [Fact]
    public async Task UserReconsent_WithoutNewRefreshToken_PreservesPreviousRefreshTokenAndRevokesOldGrant()
    {
        EnableProvider(IntegrationProvider.GoogleDrive);
        SetupExchange(access: "first", refresh: "refresh-original");
        var first = await _service.StartConnectAsync(_userId, "User", IntegrationProvider.GoogleDrive, null);
        await _service.HandleCallbackAsync(IntegrationProvider.GoogleDrive, "User", "good-code", StateFrom(first.AuthorizationUrl), null, first.SessionBindingToken);

        SetupExchange(access: "second", refresh: null);
        var second = await _service.StartConnectAsync(_userId, "User", IntegrationProvider.GoogleDrive, null);
        await _service.HandleCallbackAsync(IntegrationProvider.GoogleDrive, "User", "good-code", StateFrom(second.AuthorizationUrl), null, second.SessionBindingToken);

        var tokens = await _db.IntegrationTokens.OrderBy(t => t.ConnectedAt).ToListAsync();
        Assert.Equal(2, tokens.Count);
        var active = tokens.Single(t => t.RevokedAt == null);
        Assert.Equal(_userId, active.UserId);
        Assert.Null(active.ConnectedByAdminId);
        Assert.Equal("second", _protector.Unprotect(active.AccessTokenEncrypted));
        Assert.Equal("refresh-original", _protector.Unprotect(active.RefreshTokenEncrypted!));
        Assert.Single(tokens, t => t.Status == "Revoked");
    }

    [Fact]
    public async Task GetUserIntegrations_ReflectsOwnGrantsOnly()
    {
        EnableProvider(IntegrationProvider.LinkedIn);
        AddUserToken(IntegrationProvider.LinkedIn, DateTime.UtcNow.AddHours(1));
        AddUserToken(IntegrationProvider.GoogleDrive, DateTime.UtcNow.AddHours(1), userId: Guid.NewGuid());

        var result = await _service.GetUserIntegrationsAsync(_userId);

        Assert.True(result.Single(r => r.Provider == "LinkedIn").Connected);
        var drive = result.Single(r => r.Provider == "GoogleDrive");
        Assert.False(drive.Connected);
        Assert.Equal("Disabled", drive.Status);
    }

    [Fact]
    public async Task DisconnectAdmin_DisablesConfigRevokesAllGrantsAndIsIdempotent()
    {
        EnableProvider(IntegrationProvider.LinkedIn);
        var userToken = AddUserToken(IntegrationProvider.LinkedIn, DateTime.UtcNow.AddHours(1));
        _provider.Setup(p => p.RevokeTokenAsync(IntegrationProvider.LinkedIn, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        await _service.DisconnectAdminAsync(_adminId, IntegrationProvider.LinkedIn);
        await _service.DisconnectAdminAsync(_adminId, IntegrationProvider.LinkedIn);

        var cfg = await _db.IntegrationConfigs.SingleAsync();
        Assert.False(cfg.IsEnabled);
        Assert.Equal("Disabled", cfg.Status);
        Assert.Null(cfg.LastErrorCode);
        Assert.Equal("Revoked", userToken.Status);
        Assert.NotNull(userToken.RevokedAt);
        _provider.Verify(p => p.RevokeTokenAsync(IntegrationProvider.LinkedIn, "user-access", It.IsAny<CancellationToken>()), Times.Once);
        _activity.Verify(a => a.PublishAsync("IntegrationDisconnected", _adminId, "Admin", It.IsAny<IReadOnlyDictionary<string, string?>>(), null, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DisconnectAdmin_RemoteRevokeFailure_KeepsLocalDisableAndMarksPending()
    {
        EnableProvider(IntegrationProvider.GoogleDrive);
        var token = AddUserToken(IntegrationProvider.GoogleDrive, DateTime.UtcNow.AddHours(1));
        _provider.Setup(p => p.RevokeTokenAsync(It.IsAny<IntegrationProvider>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await _service.DisconnectAdminAsync(_adminId, IntegrationProvider.GoogleDrive);

        var cfg = await _db.IntegrationConfigs.SingleAsync();
        Assert.False(cfg.IsEnabled);
        Assert.Equal("REMOTE_REVOKE_PENDING", cfg.LastErrorCode);
        Assert.True(token.RevocationPending);
        Assert.Equal("Revoked", token.Status);
    }

    [Fact]
    public async Task DisconnectAdmin_WithoutConfigButActiveTokens_CreatesDisabledConfig()
    {
        AddUserToken(IntegrationProvider.LinkedIn, DateTime.UtcNow.AddHours(1));
        await _service.DisconnectAdminAsync(_adminId, IntegrationProvider.LinkedIn);
        Assert.False((await _db.IntegrationConfigs.SingleAsync()).IsEnabled);
    }

    [Fact]
    public async Task DisconnectUser_RevokesOnlyOwnGrantAndIsIdempotent()
    {
        var own = AddUserToken(IntegrationProvider.LinkedIn, DateTime.UtcNow.AddHours(1));
        var foreign = AddUserToken(IntegrationProvider.LinkedIn, DateTime.UtcNow.AddHours(1), userId: Guid.NewGuid());
        _provider.Setup(p => p.RevokeTokenAsync(It.IsAny<IntegrationProvider>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await _service.DisconnectUserAsync(_userId, IntegrationProvider.LinkedIn);
        await _service.DisconnectUserAsync(_userId, IntegrationProvider.LinkedIn);

        Assert.Equal("Revoked", own.Status);
        Assert.True(own.RevocationPending);
        Assert.Equal("Active", foreign.Status);
        _activity.Verify(a => a.PublishAsync("IntegrationDisconnected", _userId, "User", It.IsAny<IReadOnlyDictionary<string, string?>>(), null, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetValidUserAccessToken_ProviderDisabled_Throws()
    {
        var ex = await Assert.ThrowsAsync<IntegrationConflictException>(() =>
            _service.GetValidUserAccessTokenAsync(_userId, IntegrationProvider.LinkedIn));
        Assert.Equal("INTEGRATION_DISABLED", ex.ErrorCode);
    }

    [Fact]
    public async Task GetValidUserAccessToken_NeverFallsBackToAdminGrant()
    {
        EnableProvider(IntegrationProvider.LinkedIn);
        _db.IntegrationTokens.Add(new IntegrationToken
        {
            Id = Guid.NewGuid(),
            Provider = IntegrationProvider.LinkedIn,
            ConnectedByAdminId = _adminId,
            AccessTokenEncrypted = _protector.Protect("admin-access"),
            ExpiresAt = DateTime.UtcNow.AddHours(1),
            ConnectedAt = DateTime.UtcNow,
            Status = "Active",
            SubjectId = "admin"
        });
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<IntegrationConflictException>(() =>
            _service.GetValidUserAccessTokenAsync(_userId, IntegrationProvider.LinkedIn));
        Assert.Equal("INTEGRATION_RECONNECT_REQUIRED", ex.ErrorCode);
    }

    [Fact]
    public async Task GetValidUserAccessToken_ValidToken_ReturnsDecrypted()
    {
        EnableProvider(IntegrationProvider.LinkedIn);
        AddUserToken(IntegrationProvider.LinkedIn, _time.GetUtcNow().UtcDateTime.AddHours(1));

        var (_, access) = await _service.GetValidUserAccessTokenAsync(_userId, IntegrationProvider.LinkedIn);
        Assert.Equal("user-access", access);
    }

    [Fact]
    public async Task GetValidUserAccessToken_ExpiredWithoutRefresh_MarksReconnectRequired()
    {
        EnableProvider(IntegrationProvider.LinkedIn);
        var token = AddUserToken(IntegrationProvider.LinkedIn, _time.GetUtcNow().UtcDateTime.AddMinutes(-1), refreshPlain: null);

        await Assert.ThrowsAsync<IntegrationConflictException>(() =>
            _service.GetValidUserAccessTokenAsync(_userId, IntegrationProvider.LinkedIn));
        Assert.Equal("ReconnectRequired", token.Status);

        // Subsequent calls keep failing without contacting the provider.
        await Assert.ThrowsAsync<IntegrationConflictException>(() =>
            _service.GetValidUserAccessTokenAsync(_userId, IntegrationProvider.LinkedIn));
        _provider.Verify(p => p.RefreshAccessTokenAsync(It.IsAny<IntegrationProvider>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetValidUserAccessToken_ExpiredWithRefresh_RotatesTokens()
    {
        EnableProvider(IntegrationProvider.GoogleDrive);
        var token = AddUserToken(IntegrationProvider.GoogleDrive, _time.GetUtcNow().UtcDateTime.AddSeconds(10), refreshPlain: "refresh-1");
        _provider.Setup(p => p.RefreshAccessTokenAsync(IntegrationProvider.GoogleDrive, "refresh-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OAuthTokenExchangeResult("fresh-access", "refresh-2", _time.GetUtcNow().UtcDateTime.AddHours(1), "scope-b", "s"));

        var (_, access) = await _service.GetValidUserAccessTokenAsync(_userId, IntegrationProvider.GoogleDrive);

        Assert.Equal("fresh-access", access);
        Assert.Equal("fresh-access", _protector.Unprotect(token.AccessTokenEncrypted));
        Assert.Equal("refresh-2", _protector.Unprotect(token.RefreshTokenEncrypted!));
        Assert.Equal("scope-b", token.Scope);
    }

    [Fact]
    public async Task GetValidUserAccessToken_InvalidGrantOnRefresh_MarksReconnectRequired()
    {
        EnableProvider(IntegrationProvider.GoogleDrive);
        var token = AddUserToken(IntegrationProvider.GoogleDrive, _time.GetUtcNow().UtcDateTime.AddMinutes(-5));
        _provider.Setup(p => p.RefreshAccessTokenAsync(It.IsAny<IntegrationProvider>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OAuthInvalidGrantException("revoked"));

        var ex = await Assert.ThrowsAsync<IntegrationConflictException>(() =>
            _service.GetValidUserAccessTokenAsync(_userId, IntegrationProvider.GoogleDrive));

        Assert.Equal("INTEGRATION_RECONNECT_REQUIRED", ex.ErrorCode);
        Assert.Equal("ReconnectRequired", token.Status);
    }
}
