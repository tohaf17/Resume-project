using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using ResumeMaker.Application.DTOs;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;
using ResumeMaker.Application.Interfaces.Repositories;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.Services;

public class AdminAuthService : IAdminAuthService
{
    private readonly IUserRepository _repository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenGenerator _jwtGenerator;
    private readonly TimeProvider _timeProvider;
    private readonly AppDbContext? _dbContext;
    private readonly AdminAccessOptions _adminAccessOptions;
    private readonly IConfiguration? _configuration;

    public AdminAuthService(
        IUserRepository repository,
        IPasswordHasher passwordHasher,
        IJwtTokenGenerator jwtGenerator,
        TimeProvider? timeProvider = null,
        AppDbContext? dbContext = null,
        IOptions<AdminAccessOptions>? adminAccessOptions = null,
        IConfiguration? configuration = null)
    {
        _repository = repository;
        _passwordHasher = passwordHasher;
        _jwtGenerator = jwtGenerator;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _dbContext = dbContext;
        _adminAccessOptions = adminAccessOptions?.Value ?? new AdminAccessOptions();
        _configuration = configuration;
    }

    public async Task<(AdminLoginResponse? Response, string? Error)> LoginAsync(
        AdminLoginRequest request,
        CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            return (null, "Email та пароль є обов'язковими.");

        var user = await _repository.GetUserByEmailAsync(request.Email, token);

        if (user is null ||
            string.IsNullOrWhiteSpace(user.PasswordHash) ||
            !_passwordHasher.VerifyPassword(request.Password, user.PasswordHash))
        {
            return (null, "Невірний email або пароль.");
        }

        if (user.Role != UserRole.Admin)
            return (null, "Доступ заборонено. Недостатньо прав.");

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var accessToken = _jwtGenerator.GenerateAccessToken(user);
        var (rawRefreshToken, refreshTokenHash, refreshExpiresAt) = _jwtGenerator.GenerateRefreshToken();

        var refreshTokenEntity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = refreshTokenHash,
            ExpiresAt = refreshExpiresAt,
            CreatedAt = utcNow
        };

        await _repository.AddRefreshTokenAsync(refreshTokenEntity, token);
        await _repository.SaveChangesAsync(token);

        var response = new AdminLoginResponse(
            AccessToken: accessToken,
            RefreshToken: rawRefreshToken,
            User: new AdminUserDto(user.Id, user.Email!, user.Role.ToString()));

        return (response, null);
    }

    public async Task<(string? LoginUrl, string? Token, string? Error)> IssueTelegramMagicLinkAsync(
        string? accessPhrase,
        long chatId,
        string? telegramUsername,
        CancellationToken cancellationToken = default)
    {
        if (_dbContext is null)
            throw new InvalidOperationException("AppDbContext is required for Telegram admin login.");

        var explicitPhrase = !string.IsNullOrWhiteSpace(_adminAccessOptions.AccessPhrase)
            ? _adminAccessOptions.AccessPhrase.Trim()
            : _configuration?["AdminAccess:AccessPhrase"]?.Trim();
        var isDefaultPlaceholder = string.Equals(explicitPhrase, "rm-admin-2026", StringComparison.Ordinal);
        var bootstrapPassword = _configuration?["AdminBootstrap:Password"]?.Trim();

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var adminUser = await _dbContext.Users
            .OrderBy(u => u.CreatedAt)
            .FirstOrDefaultAsync(u => u.Role == UserRole.Admin && !u.IsDeletionScheduled, cancellationToken);

        var hasAdminPasswordHash = adminUser is not null && !string.IsNullOrWhiteSpace(adminUser.PasswordHash);
        if (string.IsNullOrWhiteSpace(explicitPhrase) &&
            string.IsNullOrWhiteSpace(bootstrapPassword) &&
            !hasAdminPasswordHash)
        {
            return (null, null, "Сід доступу адміністратора не налаштований на сервері.");
        }

        var providedPhrase = accessPhrase?.Trim() ?? string.Empty;
        var isValid = false;
        if (!string.IsNullOrWhiteSpace(providedPhrase))
        {
            if (!string.IsNullOrWhiteSpace(explicitPhrase) && !isDefaultPlaceholder)
            {
                isValid = FixedTimeStringEquals(providedPhrase, explicitPhrase);
            }
            else if (!string.IsNullOrWhiteSpace(bootstrapPassword) || hasAdminPasswordHash)
            {
                if (!string.IsNullOrWhiteSpace(bootstrapPassword) && FixedTimeStringEquals(providedPhrase, bootstrapPassword))
                    isValid = true;
                else if (hasAdminPasswordHash && _passwordHasher.VerifyPassword(providedPhrase, adminUser!.PasswordHash!))
                    isValid = true;
            }
            else if (!string.IsNullOrWhiteSpace(explicitPhrase))
            {
                isValid = FixedTimeStringEquals(providedPhrase, explicitPhrase);
            }
        }

        if (!isValid)
            return (null, null, "Невірний сід доступу адміністратора.");

        if (adminUser is null)
        {
            var defaultEmail = string.IsNullOrWhiteSpace(_adminAccessOptions.DefaultAdminEmail)
                ? "admin@resumemaker.local"
                : _adminAccessOptions.DefaultAdminEmail.Trim();

            adminUser = new User
            {
                Id = Guid.NewGuid(),
                Email = defaultEmail,
                Role = UserRole.Admin,
                CreatedAt = utcNow
            };
            _dbContext.Users.Add(adminUser);
        }

        var rawToken = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var tokenHash = ComputeSha256Hex(rawToken);
        var ttlMinutes = _adminAccessOptions.LinkTtlMinutes > 0 ? _adminAccessOptions.LinkTtlMinutes : 10;

        _dbContext.AdminMagicLinks.Add(new AdminMagicLink
        {
            Id = Guid.NewGuid(),
            TokenHash = tokenHash,
            AdminUserId = adminUser.Id,
            TelegramChatId = chatId,
            TelegramUsername = telegramUsername,
            CreatedAt = utcNow,
            ExpiresAt = utcNow.AddMinutes(ttlMinutes)
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        var frontendBase = ResolveFrontendBaseUrl();
        var loginUrl = $"{frontendBase}/admin/login?magicToken={Uri.EscapeDataString(rawToken)}";
        return (loginUrl, rawToken, null);
    }

    public async Task<(AdminLoginResponse? Response, string? Error)> RedeemMagicLinkAsync(
        string? magicToken,
        CancellationToken cancellationToken = default)
    {
        if (_dbContext is null)
            throw new InvalidOperationException("AppDbContext is required for Telegram admin login.");

        if (string.IsNullOrWhiteSpace(magicToken))
            return (null, "Токен входу адміністратора відсутній.");

        var tokenHash = ComputeSha256Hex(magicToken.Trim());
        var link = await _dbContext.AdminMagicLinks
            .FirstOrDefaultAsync(l => l.TokenHash == tokenHash, cancellationToken);

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        if (link is null || link.ConsumedAt is not null || link.ExpiresAt <= utcNow)
            return (null, "Посилання для входу адміністратора недійсне або прострочене.");

        var adminUser = await _dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == link.AdminUserId && u.Role == UserRole.Admin, cancellationToken);

        if (adminUser is null || adminUser.IsDeletionScheduled)
            return (null, "Акаунт адміністратора не знайдено.");

        link.ConsumedAt = utcNow;

        var (rawRefreshToken, refreshTokenHash, refreshExpiresAt) = _jwtGenerator.GenerateRefreshToken();
        var refreshTokenEntity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = adminUser.Id,
            TokenHash = refreshTokenHash,
            ExpiresAt = refreshExpiresAt,
            CreatedAt = utcNow
        };
        _dbContext.RefreshTokens.Add(refreshTokenEntity);

        var accessToken = _jwtGenerator.GenerateAccessToken(adminUser, refreshTokenEntity.Id);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var emailOrFallback = !string.IsNullOrWhiteSpace(adminUser.Email)
            ? adminUser.Email
            : "admin@resumemaker.local";

        return (new AdminLoginResponse(
            AccessToken: accessToken,
            RefreshToken: rawRefreshToken,
            User: new AdminUserDto(adminUser.Id, emailOrFallback, adminUser.Role.ToString())), null);
    }

    private string ResolveFrontendBaseUrl()
    {
        var configured = _configuration?["Frontend:BaseUrl"]
            ?? _configuration?["FrontendUrl"]
            ?? _configuration?.GetSection("Cors:AllowedOrigins").Get<string[]>()?.FirstOrDefault()
            ?? _configuration?["Integrations:FrontendBaseUrl"]
            ?? "http://localhost:3000";

        return configured.Trim().TrimEnd('/');
    }

    private static bool FixedTimeStringEquals(string a, string b)
    {
        var aHash = SHA256.HashData(Encoding.UTF8.GetBytes(a));
        var bHash = SHA256.HashData(Encoding.UTF8.GetBytes(b));
        return CryptographicOperations.FixedTimeEquals(aHash, bHash);
    }

    private static string ComputeSha256Hex(string input) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
