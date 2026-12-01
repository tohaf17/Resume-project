using Microsoft.Extensions.Options;
using Moq;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Interfaces.Repositories;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Services;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public class TelegramAuthServiceBranchCoverageTests
{
    private static readonly DateTime FixedUtcNow = DateTime.SpecifyKind(
        DateTime.Parse("2026-12-01T12:00:00Z", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal),
        DateTimeKind.Utc);

    private readonly Mock<ITelegramAuthRepository> _telegramRepoMock = new();
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IJwtTokenGenerator> _jwtGeneratorMock = new();
    private readonly FixedTimeProvider _timeProvider = new(FixedUtcNow);
    private readonly TelegramAuthService _service;

    public TelegramAuthServiceBranchCoverageTests()
    {
        var botOptions = Options.Create(new TelegramBotOptions
        {
            Username = "resume_maker_test_bot",
            Token = "test_token"
        });

        _service = new TelegramAuthService(
            _telegramRepoMock.Object,
            _userRepoMock.Object,
            botOptions,
            _jwtGeneratorMock.Object,
            _timeProvider);
    }

    [Fact]
    public async Task InitAsync_CreatesPendingRequestAndReturnsDeepLinkWith300SecondsExpiry()
    {
        // Arrange
        TelegramAuthRequest? captured = null;
        _telegramRepoMock
            .Setup(r => r.AddAsync(It.IsAny<TelegramAuthRequest>(), It.IsAny<CancellationToken>()))
            .Callback<TelegramAuthRequest, CancellationToken>((req, _) => captured = req)
            .Returns(Task.CompletedTask);

        // Act
        var response = await _service.InitAsync();

        // Assert
        Assert.NotNull(captured);
        Assert.Equal(StatusRequest.Pending, captured.Status);
        Assert.Equal(FixedUtcNow, captured.CreatedAt);
        Assert.Equal(FixedUtcNow.AddMinutes(5), captured.ExpiresAt);
        Assert.Equal(captured.Id, response.RequestId);
        Assert.Equal($"https://t.me/resume_maker_test_bot?start={captured.Id}", response.TelegramDeepLink);
        Assert.Equal(300, response.ExpiresInSeconds);
        _telegramRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(StatusRequest.CodeIssued)]
    [InlineData(StatusRequest.Confirmed)]
    [InlineData(StatusRequest.Expired)]
    public async Task IssueCodeAsync_WhenStatusIsNotPending_ReturnsNullWithoutSaving(StatusRequest status)
    {
        // Arrange
        var requestId = Guid.NewGuid();
        var authRequest = new TelegramAuthRequest
        {
            Id = requestId,
            Status = status,
            CreatedAt = FixedUtcNow.AddMinutes(-1),
            ExpiresAt = FixedUtcNow.AddMinutes(4)
        };

        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(authRequest);

        // Act
        var otp = await _service.IssueCodeAsync(requestId, "ivan_user", 12345L);

        // Assert
        Assert.Null(otp);
        _telegramRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetStatusAsync_WhenRequestMissing_ReturnsNull()
    {
        // Arrange
        var requestId = Guid.NewGuid();
        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TelegramAuthRequest?)null);

        // Act
        var result = await _service.GetStatusAsync(requestId);

        // Assert
        Assert.Null(result);
    }

    [Theory]
    [InlineData(StatusRequest.Pending)]
    [InlineData(StatusRequest.CodeIssued)]
    public async Task GetStatusAsync_WhenPendingOrCodeIssuedExpiredAtExactBoundary_MarksExpiredAndSaves(StatusRequest initialStatus)
    {
        // Arrange
        var requestId = Guid.NewGuid();
        var authRequest = new TelegramAuthRequest
        {
            Id = requestId,
            Status = initialStatus,
            CreatedAt = FixedUtcNow.AddMinutes(-5),
            ExpiresAt = FixedUtcNow
        };

        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(authRequest);

        // Act
        var result = await _service.GetStatusAsync(requestId);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Expired", result.Status);
        Assert.Equal(StatusRequest.Expired, authRequest.Status);
        _telegramRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(StatusRequest.Pending, 3)]
    [InlineData(StatusRequest.Confirmed, -10)]
    public async Task GetStatusAsync_WhenConfirmedOrActive_ReturnsCurrentStatusWithoutSaving(
        StatusRequest initialStatus,
        int expiresOffsetMinutes)
    {
        // Arrange
        var requestId = Guid.NewGuid();
        var authRequest = new TelegramAuthRequest
        {
            Id = requestId,
            Status = initialStatus,
            CreatedAt = FixedUtcNow.AddMinutes(-2),
            ExpiresAt = FixedUtcNow.AddMinutes(expiresOffsetMinutes)
        };

        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(authRequest);

        // Act
        var result = await _service.GetStatusAsync(requestId);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(initialStatus.ToString(), result.Status);
        _telegramRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task VerifyAuthAsync_WhenRequestNotFound_ReturnsNotFoundError()
    {
        // Arrange
        var requestId = Guid.NewGuid();
        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TelegramAuthRequest?)null);

        // Act
        var (response, error) = await _service.VerifyAuthAsync(new VerifyTelegramAuthRequest(requestId, "482913"));

        // Assert
        Assert.Null(response);
        Assert.Equal("Заявку авторизації не знайдено.", error);
    }

    // TC-005: First wrong OTP increments Attempts to 1 and keeps status CodeIssued.
    [Fact]
    public async Task VerifyAuthAsync_WhenFirstWrongOtpAttempt_IncrementsAttemptsToOneAndKeepsCodeIssued()
    {
        // Arrange
        var requestId = Guid.NewGuid();
        var authRequest = new TelegramAuthRequest
        {
            Id = requestId,
            Status = StatusRequest.CodeIssued,
            TelegramChatId = 123456789L,
            CodeHash = CreateOtpHash("482913"),
            Attempts = 0,
            CreatedAt = FixedUtcNow.AddMinutes(-1),
            ExpiresAt = FixedUtcNow.AddMinutes(4)
        };

        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(authRequest);

        // Act
        var (response, error) = await _service.VerifyAuthAsync(new VerifyTelegramAuthRequest(requestId, "111111"));

        // Assert
        Assert.Null(response);
        Assert.Equal("Невірний код підтвердження. Залишилось спроб: 4.", error);
        Assert.Equal(1, authRequest.Attempts);
        Assert.Equal(StatusRequest.CodeIssued, authRequest.Status);
        _telegramRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // TC-009 (boundary ExpiresAt == UtcNow): Marks request Expired, saves, and returns expiration error.
    [Fact]
    public async Task VerifyAuthAsync_WhenOtpExpiredAtExactUtcNow_MarksExpiredSavesAndReturnsExpiredError()
    {
        // Arrange
        var requestId = Guid.NewGuid();
        var authRequest = new TelegramAuthRequest
        {
            Id = requestId,
            Status = StatusRequest.CodeIssued,
            TelegramChatId = 123456789L,
            CodeHash = CreateOtpHash("482913"),
            Attempts = 0,
            CreatedAt = FixedUtcNow.AddMinutes(-5),
            ExpiresAt = FixedUtcNow
        };

        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(authRequest);

        // Act
        var (response, error) = await _service.VerifyAuthAsync(new VerifyTelegramAuthRequest(requestId, "482913"));

        // Assert
        Assert.Null(response);
        Assert.Equal("Термін дії коду вийшов.", error);
        Assert.Equal(StatusRequest.Expired, authRequest.Status);
        _telegramRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task VerifyAuthAsync_WhenTelegramChatIdMissing_ReturnsMissingTelegramUserError()
    {
        // Arrange
        var requestId = Guid.NewGuid();
        var authRequest = new TelegramAuthRequest
        {
            Id = requestId,
            Status = StatusRequest.CodeIssued,
            TelegramChatId = null,
            CodeHash = CreateOtpHash("482913"),
            Attempts = 0,
            CreatedAt = FixedUtcNow.AddMinutes(-1),
            ExpiresAt = FixedUtcNow.AddMinutes(4)
        };

        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(authRequest);

        // Act
        var (response, error) = await _service.VerifyAuthAsync(new VerifyTelegramAuthRequest(requestId, "482913"));

        // Assert
        Assert.Null(response);
        Assert.Equal("Telegram-користувача для заявки не знайдено.", error);
    }

    // TC-004 (existing user): Updates changed TelegramUsername and sets IsNewUser = false.
    [Fact]
    public async Task VerifyAuthAsync_WhenExistingUserHasUpdatedUsername_UpdatesUsernameAndSetsIsNewUserFalse()
    {
        // Arrange
        var requestId = Guid.NewGuid();
        const long chatId = 999888777L;
        var existingUser = new User
        {
            Id = Guid.NewGuid(),
            TelegramUserId = chatId,
            TelegramUsername = "old_username",
            Role = UserRole.User,
            CreatedAt = FixedUtcNow.AddDays(-5)
        };

        var authRequest = new TelegramAuthRequest
        {
            Id = requestId,
            Status = StatusRequest.CodeIssued,
            TelegramChatId = chatId,
            TelegramUsername = "new_username",
            CodeHash = CreateOtpHash("482913"),
            Attempts = 0,
            CreatedAt = FixedUtcNow.AddMinutes(-1),
            ExpiresAt = FixedUtcNow.AddMinutes(4)
        };

        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(authRequest);

        _userRepoMock
            .Setup(r => r.GetUserByTelegramIdAsync(chatId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingUser);

        _jwtGeneratorMock
            .Setup(g => g.GenerateAccessToken(existingUser))
            .Returns("existing-user-jwt");

        _jwtGeneratorMock
            .Setup(g => g.GenerateRefreshToken())
            .Returns(("raw-refresh", "hash-refresh", FixedUtcNow.AddDays(30)));

        // Act
        var (response, error) = await _service.VerifyAuthAsync(new VerifyTelegramAuthRequest(requestId, "482913"));

        // Assert
        Assert.Null(error);
        Assert.NotNull(response);
        Assert.False(response.IsNewUser);
        Assert.Equal("new_username", existingUser.TelegramUsername);
        Assert.Equal("new_username", response.User.TelegramUsername);
        _userRepoMock.Verify(r => r.AddUserAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid-without-colon")]
    [InlineData("NOT_HEX:ALSO_NOT_HEX")]
    public async Task VerifyAuthAsync_WhenStoredCodeHashIsNullOrMalformed_TreatsCodeAsInvalid(string? storedCodeHash)
    {
        // Arrange
        var requestId = Guid.NewGuid();
        var authRequest = new TelegramAuthRequest
        {
            Id = requestId,
            Status = StatusRequest.CodeIssued,
            TelegramChatId = 123456789L,
            CodeHash = storedCodeHash,
            Attempts = 0,
            CreatedAt = FixedUtcNow.AddMinutes(-1),
            ExpiresAt = FixedUtcNow.AddMinutes(4)
        };

        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(authRequest);

        // Act
        var (response, error) = await _service.VerifyAuthAsync(new VerifyTelegramAuthRequest(requestId, "482913"));

        // Assert
        Assert.Null(response);
        Assert.Equal("Невірний код підтвердження. Залишилось спроб: 4.", error);
        Assert.Equal(1, authRequest.Attempts);
    }

    // TC-011: Empty or whitespace refresh token returns validation error.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RefreshTokenAsync_WhenTokenIsEmptyOrWhitespace_ReturnsValidationError(string? refreshToken)
    {
        // Arrange
        var request = new RefreshTokenRequest(refreshToken);

        // Act
        var (response, error) = await _service.RefreshTokenAsync(request);

        // Assert
        Assert.Null(response);
        Assert.Equal("Refresh token не може бути порожнім.", error);
    }

    [Fact]
    public async Task RefreshTokenAsync_WhenTokenUserNavigationIsNull_ReturnsUserNotFoundError()
    {
        // Arrange
        const string rawToken = "orphan-token";
        var tokenHash = ComputeSha256Hex(rawToken);
        var existingToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            User = null,
            TokenHash = tokenHash,
            CreatedAt = FixedUtcNow.AddHours(-1),
            ExpiresAt = FixedUtcNow.AddDays(5),
            RevokedAt = null
        };

        _userRepoMock
            .Setup(r => r.GetRefreshTokenByHashAsync(tokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingToken);

        // Act
        var (response, error) = await _service.RefreshTokenAsync(new RefreshTokenRequest(rawToken));

        // Assert
        Assert.Null(response);
        Assert.Equal("Користувача для refresh token не знайдено.", error);
    }

    [Fact]
    public async Task RefreshTokenAsync_WhenTryRevokeFailsConcurrently_ReturnsAlreadyRevokedError()
    {
        // Arrange
        const string rawToken = "race-token";
        var tokenHash = ComputeSha256Hex(rawToken);
        var user = new User { Id = Guid.NewGuid(), Role = UserRole.User };
        var existingToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            User = user,
            TokenHash = tokenHash,
            CreatedAt = FixedUtcNow.AddHours(-1),
            ExpiresAt = FixedUtcNow.AddDays(5),
            RevokedAt = null
        };

        _userRepoMock
            .Setup(r => r.GetRefreshTokenByHashAsync(tokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingToken);

        _userRepoMock
            .Setup(r => r.TryRevokeRefreshTokenAsync(tokenHash, FixedUtcNow, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        // Act
        var (response, error) = await _service.RefreshTokenAsync(new RefreshTokenRequest(rawToken));

        // Assert
        Assert.Null(response);
        Assert.Equal("Недійсний або вже відкликаний refresh token.", error);
    }

    [Fact]
    public async Task LogoutAsync_WhenTokenMatchesUserAndNotRevoked_RevokesAndReturnsTrue()
    {
        // Arrange
        var userId = Guid.NewGuid();
        const string rawToken = "logout-raw-token";
        var tokenHash = ComputeSha256Hex(rawToken);
        var existingToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = tokenHash,
            CreatedAt = FixedUtcNow.AddHours(-1),
            ExpiresAt = FixedUtcNow.AddDays(5),
            RevokedAt = null
        };

        _userRepoMock
            .Setup(r => r.GetRefreshTokenByHashAsync(tokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingToken);

        _userRepoMock
            .Setup(r => r.TryRevokeRefreshTokenAsync(tokenHash, FixedUtcNow, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var result = await _service.LogoutAsync(userId, rawToken);

        // Assert
        Assert.True(result);
        _userRepoMock.Verify(
            r => r.TryRevokeRefreshTokenAsync(tokenHash, FixedUtcNow, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData("", false, true, false)]
    [InlineData("missing-token", false, true, false)]
    [InlineData("other-user-token", true, false, false)]
    [InlineData("revoked-token", true, true, true)]
    public async Task LogoutAsync_WhenEmptyMissingWrongUserOrAlreadyRevoked_ReturnsFalse(
        string? rawToken,
        bool tokenExists,
        bool sameUser,
        bool alreadyRevoked)
    {
        // Arrange
        var currentUserId = Guid.NewGuid();
        if (!string.IsNullOrWhiteSpace(rawToken))
        {
            var tokenHash = ComputeSha256Hex(rawToken);
            RefreshToken? existingToken = tokenExists
                ? new RefreshToken
                {
                    Id = Guid.NewGuid(),
                    UserId = sameUser ? currentUserId : Guid.NewGuid(),
                    TokenHash = tokenHash,
                    ExpiresAt = FixedUtcNow.AddDays(5),
                    RevokedAt = alreadyRevoked ? FixedUtcNow.AddMinutes(-1) : null
                }
                : null;

            _userRepoMock
                .Setup(r => r.GetRefreshTokenByHashAsync(tokenHash, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existingToken);
        }

        // Act
        var result = await _service.LogoutAsync(currentUserId, rawToken);

        // Assert
        Assert.False(result);
        _userRepoMock.Verify(
            r => r.TryRevokeRefreshTokenAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private static string CreateOtpHash(string otpCode)
    {
        var salt = Encoding.UTF8.GetBytes("0123456789ABCDEF");
        var hash = SHA256.HashData(salt.Concat(Encoding.UTF8.GetBytes(otpCode)).ToArray());
        return $"{Convert.ToHexString(salt)}:{Convert.ToHexString(hash)}";
    }

    private static string ComputeSha256Hex(string rawValue) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawValue)));

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        private readonly DateTimeOffset _utcNow = new(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }
}
