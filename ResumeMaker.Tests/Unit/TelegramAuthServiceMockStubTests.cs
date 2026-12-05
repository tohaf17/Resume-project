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

public class TelegramAuthServiceMockStubTests
{
    private static readonly DateTime FixedUtcNow = DateTime.SpecifyKind(
        DateTime.Parse("2026-12-01T12:00:00Z", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal),
        DateTimeKind.Utc);

    private readonly Mock<ITelegramAuthRepository> _telegramRepoMock = new();
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IJwtTokenGenerator> _jwtGeneratorMock = new();
    private readonly FixedTimeProvider _timeProvider = new(FixedUtcNow);
    private readonly TelegramAuthService _service;

    public TelegramAuthServiceMockStubTests()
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

    // -------------------------------------------------------------------------
    // MOCK TESTS (interaction verification: Times.Once, It.Is<...>, Times.Never)
    // -------------------------------------------------------------------------

    // TC-001 (Mock): Verifies SaveChangesAsync is invoked once when issuing OTP for an active Pending request.
    [Fact]
    public async Task IssueCodeAsync_WhenPendingRequestIsActive_SavesIssuedOtpOnce()
    {
        // Arrange
        var requestId = Guid.NewGuid();
        var authRequest = new TelegramAuthRequest
        {
            Id = requestId,
            Status = StatusRequest.Pending,
            CreatedAt = FixedUtcNow.AddMinutes(-1),
            ExpiresAt = FixedUtcNow.AddMinutes(4)
        };

        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(authRequest);

        // Act
        var otpCode = await _service.IssueCodeAsync(requestId, "ivan_dev", 123456789L);

        // Assert
        Assert.NotNull(otpCode);
        Assert.Equal(6, otpCode.Length);
        Assert.True(int.TryParse(otpCode, NumberStyles.None, CultureInfo.InvariantCulture, out _));
        Assert.Equal(StatusRequest.CodeIssued, authRequest.Status);
        Assert.Equal(123456789L, authRequest.TelegramChatId);
        Assert.Equal("ivan_dev", authRequest.TelegramUsername);
        Assert.False(string.IsNullOrWhiteSpace(authRequest.CodeHash));

        _telegramRepoMock.Verify(
            r => r.GetByIdAsync(It.Is<Guid>(id => id == requestId), It.IsAny<CancellationToken>()),
            Times.Once);
        _telegramRepoMock.Verify(
            r => r.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // TC-004 (Mock): Verifies exact User, RefreshToken, and JWT generator arguments and Times.Once calls.
    [Fact]
    public async Task VerifyAuthAsync_WhenValidOtpForNewUser_PersistsUserAndRefreshTokenWithExpectedArgumentsOnce()
    {
        // Arrange
        var requestId = Guid.NewGuid();
        const string otpCode = "482913";
        const long chatId = 123456789L;
        const string expectedRefreshHash = "EXPECTED_REFRESH_HASH";

        var authRequest = new TelegramAuthRequest
        {
            Id = requestId,
            Status = StatusRequest.CodeIssued,
            TelegramChatId = chatId,
            TelegramUsername = "ivan_user",
            CodeHash = CreateOtpHash(otpCode),
            Attempts = 0,
            CreatedAt = FixedUtcNow.AddMinutes(-1),
            ExpiresAt = FixedUtcNow.AddMinutes(4)
        };

        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(authRequest);

        _userRepoMock
            .Setup(r => r.GetUserByTelegramIdAsync(chatId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        _jwtGeneratorMock
            .Setup(g => g.GenerateAccessToken(It.IsAny<User>(), It.IsAny<Guid?>()))
            .Returns("jwt-access-token");

        _jwtGeneratorMock
            .Setup(g => g.GenerateRefreshToken())
            .Returns(("raw-refresh-token", expectedRefreshHash, FixedUtcNow.AddDays(30)));

        // Act
        var (response, error) = await _service.VerifyAuthAsync(new VerifyTelegramAuthRequest(requestId, otpCode));

        // Assert
        Assert.Null(error);
        Assert.NotNull(response);
        Assert.True(response.IsNewUser);
        Assert.Equal("jwt-access-token", response.AccessToken);
        Assert.Equal("raw-refresh-token", response.RefreshToken);
        Assert.Equal(StatusRequest.Confirmed, authRequest.Status);

        _userRepoMock.Verify(
            r => r.AddUserAsync(
                It.Is<User>(u =>
                    u.TelegramUserId == chatId &&
                    u.TelegramUsername == "ivan_user" &&
                    u.Role == UserRole.User &&
                    u.CreatedAt == FixedUtcNow),
                It.IsAny<CancellationToken>()),
            Times.Once);

        _jwtGeneratorMock.Verify(
            g => g.GenerateAccessToken(
                It.Is<User>(u =>
                    u.TelegramUserId == chatId &&
                    u.Role == UserRole.User),
                It.Is<Guid?>(sid => sid.HasValue && sid.Value != Guid.Empty)),
            Times.Once);

        _userRepoMock.Verify(
            r => r.AddRefreshTokenAsync(
                It.Is<RefreshToken>(rt =>
                    rt.TokenHash == expectedRefreshHash &&
                    rt.CreatedAt == FixedUtcNow &&
                    rt.ExpiresAt == FixedUtcNow.AddDays(30)),
                It.IsAny<CancellationToken>()),
            Times.Once);

        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // TC-002 (Mock, boundary): Verifies SaveChangesAsync is never called when ExpiresAt == UtcNow.
    [Fact]
    public async Task IssueCodeAsync_WhenRequestExpiredAtExactUtcNow_NeverSavesChanges()
    {
        // Arrange
        var requestId = Guid.NewGuid();
        var authRequest = new TelegramAuthRequest
        {
            Id = requestId,
            Status = StatusRequest.Pending,
            CreatedAt = FixedUtcNow.AddMinutes(-5),
            ExpiresAt = FixedUtcNow
        };

        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(authRequest);

        // Act
        var otpCode = await _service.IssueCodeAsync(requestId, "ivan_user", 123456789L);

        // Assert
        Assert.Null(otpCode);
        Assert.Equal(StatusRequest.Pending, authRequest.Status);

        _telegramRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    // TC-006, TC-007 (Mock, negative & boundary): Verifies JWT generator and repositories are never called on invalid OTP format.
    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12A456")]
    public async Task VerifyAuthAsync_WhenOtpFormatIsInvalid_NeverCallsJwtGeneratorOrSavesChanges(string invalidCode)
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
        var (response, error) = await _service.VerifyAuthAsync(new VerifyTelegramAuthRequest(requestId, invalidCode));

        // Assert
        Assert.Null(response);
        Assert.Equal("Код має містити рівно 6 цифр.", error);

        _jwtGeneratorMock.Verify(g => g.GenerateAccessToken(It.IsAny<User>()), Times.Never);
        _userRepoMock.Verify(
            r => r.AddRefreshTokenAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _telegramRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    // TC-010 (Mock): Verifies refresh token rotation revokes exact SHA-256 hash once and saves rotated token once.
    [Fact]
    public async Task RefreshTokenAsync_WhenActiveTokenProvided_RevokesCurrentHashOnceAndAddsRotatedToken()
    {
        // Arrange
        const string rawRefreshToken = "valid-raw-refresh-token";
        var expectedOldHash = ComputeSha256Hex(rawRefreshToken);
        var user = new User
        {
            Id = Guid.NewGuid(),
            TelegramUserId = 555777L,
            TelegramUsername = "ivan_user",
            Role = UserRole.User,
            CreatedAt = FixedUtcNow.AddDays(-1)
        };

        var existingToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            User = user,
            TokenHash = expectedOldHash,
            CreatedAt = FixedUtcNow.AddHours(-2),
            ExpiresAt = FixedUtcNow.AddDays(7),
            RevokedAt = null
        };

        _userRepoMock
            .Setup(r => r.GetRefreshTokenByHashAsync(expectedOldHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingToken);

        _userRepoMock
            .Setup(r => r.TryRevokeRefreshTokenAsync(expectedOldHash, FixedUtcNow, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        _jwtGeneratorMock
            .Setup(g => g.GenerateAccessToken(user, It.IsAny<Guid?>()))
            .Returns("new-access-token");

        _jwtGeneratorMock
            .Setup(g => g.GenerateRefreshToken())
            .Returns(("new-raw-refresh-token", "rotated-hash", FixedUtcNow.AddDays(30)));

        // Act
        var (response, error) = await _service.RefreshTokenAsync(new RefreshTokenRequest(rawRefreshToken));

        // Assert
        Assert.Null(error);
        Assert.NotNull(response);
        Assert.Equal("new-access-token", response.AccessToken);
        Assert.Equal("new-raw-refresh-token", response.RefreshToken);

        _userRepoMock.Verify(
            r => r.TryRevokeRefreshTokenAsync(
                It.Is<string>(h => h == expectedOldHash),
                FixedUtcNow,
                It.IsAny<CancellationToken>()),
            Times.Once);

        _userRepoMock.Verify(
            r => r.AddRefreshTokenAsync(
                It.Is<RefreshToken>(rt =>
                    rt.UserId == user.Id &&
                    rt.TokenHash == "rotated-hash" &&
                    rt.CreatedAt == FixedUtcNow),
                It.IsAny<CancellationToken>()),
            Times.Once);

        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // -------------------------------------------------------------------------
    // STUB TESTS (state/output/exception verification ONLY; zero .Verify calls)
    // -------------------------------------------------------------------------

    // TC-008 (Stub, ReturnsAsync): Stubbed request with Attempts = 4 expires on the 5th failed OTP attempt.
    [Fact]
    public async Task VerifyAuthAsync_WhenFifthWrongAttempt_StubbedRequestTransitionsToExpired()
    {
        // Arrange
        var requestId = Guid.NewGuid();
        var authRequest = new TelegramAuthRequest
        {
            Id = requestId,
            Status = StatusRequest.CodeIssued,
            TelegramChatId = 123456789L,
            CodeHash = CreateOtpHash("482913"),
            Attempts = 4,
            CreatedAt = FixedUtcNow.AddMinutes(-1),
            ExpiresAt = FixedUtcNow.AddMinutes(4)
        };

        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(authRequest);

        // Act
        var (response, error) = await _service.VerifyAuthAsync(new VerifyTelegramAuthRequest(requestId, "000000"));

        // Assert
        Assert.Null(response);
        Assert.Equal("Перевищено кількість спроб. Заявка анульована.", error);
        Assert.Equal(5, authRequest.Attempts);
        Assert.Equal(StatusRequest.Expired, authRequest.Status);
    }

    // TC-012, TC-013 (Stub, ReturnsAsync): Stubbed expired (ExpiresAt == UtcNow) or revoked refresh token returns error.
    [Theory]
    [InlineData(0, false)]
    [InlineData(4320, true)]
    public async Task RefreshTokenAsync_WhenStubReturnsExpiredOrRevokedToken_ReturnsUnauthorizedError(
        int minutesOffsetFromNow,
        bool isRevoked)
    {
        // Arrange
        const string rawToken = "test-refresh-token";
        var tokenHash = ComputeSha256Hex(rawToken);
        var stubbedToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            User = new User { Id = Guid.NewGuid(), Role = UserRole.User },
            TokenHash = tokenHash,
            CreatedAt = FixedUtcNow.AddDays(-1),
            ExpiresAt = FixedUtcNow.AddMinutes(minutesOffsetFromNow),
            RevokedAt = isRevoked ? FixedUtcNow.AddMinutes(-10) : null
        };

        _userRepoMock
            .Setup(r => r.GetRefreshTokenByHashAsync(tokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stubbedToken);

        // Act
        var (response, error) = await _service.RefreshTokenAsync(new RefreshTokenRequest(rawToken));

        // Assert
        Assert.Null(response);
        Assert.Equal("Недійсний або прострочений refresh token.", error);
    }

    // TC-003 (Stub, ReturnsAsync): Stubbed repository returns null when requestId is not found.
    [Fact]
    public async Task IssueCodeAsync_WhenStubReturnsNullForMissingRequest_ReturnsNull()
    {
        // Arrange
        var missingRequestId = Guid.Empty;
        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(missingRequestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TelegramAuthRequest?)null);

        // Act
        var otpCode = await _service.IssueCodeAsync(missingRequestId, "ivan_user", 123456789L);

        // Assert
        Assert.Null(otpCode);
    }

    // Stub (ThrowsAsync): Repository throws database failure exception; service propagates it cleanly.
    [Fact]
    public async Task VerifyAuthAsync_WhenRepositoryStubThrowsDatabaseException_PropagatesException()
    {
        // Arrange
        var requestId = Guid.NewGuid();
        _telegramRepoMock
            .Setup(r => r.GetByIdAsync(requestId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Database connection failed."));

        // Act
        Task Act() => _service.VerifyAuthAsync(new VerifyTelegramAuthRequest(requestId, "482913"));

        // Assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(Act);
        Assert.Equal("Database connection failed.", exception.Message);
    }

    // Stub (ThrowsAsync): SaveChangesAsync throws persistence exception during token rotation; service propagates it.
    [Fact]
    public async Task RefreshTokenAsync_WhenSaveChangesStubThrowsException_PropagatesException()
    {
        // Arrange
        const string rawToken = "valid-refresh-token";
        var tokenHash = ComputeSha256Hex(rawToken);
        var user = new User
        {
            Id = Guid.NewGuid(),
            TelegramUserId = 100200L,
            Role = UserRole.User,
            CreatedAt = FixedUtcNow.AddDays(-2)
        };

        var existingToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            User = user,
            TokenHash = tokenHash,
            CreatedAt = FixedUtcNow.AddHours(-1),
            ExpiresAt = FixedUtcNow.AddDays(10),
            RevokedAt = null
        };

        _userRepoMock
            .Setup(r => r.GetRefreshTokenByHashAsync(tokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingToken);

        _userRepoMock
            .Setup(r => r.TryRevokeRefreshTokenAsync(tokenHash, FixedUtcNow, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        _jwtGeneratorMock
            .Setup(g => g.GenerateAccessToken(user))
            .Returns("new-access-token");

        _jwtGeneratorMock
            .Setup(g => g.GenerateRefreshToken())
            .Returns(("new-raw-token", "new-hash", FixedUtcNow.AddDays(30)));

        _userRepoMock
            .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Failed to persist rotated refresh token."));

        // Act
        Task Act() => _service.RefreshTokenAsync(new RefreshTokenRequest(rawToken));

        // Assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(Act);
        Assert.Equal("Failed to persist rotated refresh token.", exception.Message);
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
