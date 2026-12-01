using Moq;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Interfaces.Repositories;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Services;
using System.Globalization;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public class AdminAuthServiceTests
{
    private static readonly DateTime FixedUtcNow = DateTime.SpecifyKind(
        DateTime.Parse("2026-12-01T12:00:00Z", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal),
        DateTimeKind.Utc);

    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IPasswordHasher> _passwordHasherMock = new();
    private readonly Mock<IJwtTokenGenerator> _jwtGeneratorMock = new();
    private readonly FixedTimeProvider _timeProvider = new(FixedUtcNow);
    private readonly AdminAuthService _service;

    public AdminAuthServiceTests()
    {
        _service = new AdminAuthService(
            _userRepoMock.Object,
            _passwordHasherMock.Object,
            _jwtGeneratorMock.Object,
            _timeProvider);
    }

    // TC-014: Valid Admin credentials return access/refresh tokens and persist RefreshToken.
    [Fact]
    public async Task LoginAsync_WhenValidAdminCredentials_ReturnsTokensAndPersistsRefreshToken()
    {
        // Arrange
        var adminUser = new User
        {
            Id = Guid.NewGuid(),
            Email = "admin@resumebuilder.app",
            PasswordHash = "hashed-password",
            Role = UserRole.Admin,
            CreatedAt = FixedUtcNow.AddDays(-10)
        };

        _userRepoMock
            .Setup(r => r.GetUserByEmailAsync("admin@resumebuilder.app", It.IsAny<CancellationToken>()))
            .ReturnsAsync(adminUser);

        _passwordHasherMock
            .Setup(h => h.VerifyPassword("Admin123!", "hashed-password"))
            .Returns(true);

        _jwtGeneratorMock
            .Setup(g => g.GenerateAccessToken(adminUser))
            .Returns("admin-access-token");

        _jwtGeneratorMock
            .Setup(g => g.GenerateRefreshToken())
            .Returns(("raw-admin-refresh", "hash-admin-refresh", FixedUtcNow.AddDays(30)));

        // Act
        var (response, error) = await _service.LoginAsync(
            new AdminLoginRequest("admin@resumebuilder.app", "Admin123!"));

        // Assert
        Assert.Null(error);
        Assert.NotNull(response);
        Assert.Equal("admin-access-token", response.AccessToken);
        Assert.Equal("raw-admin-refresh", response.RefreshToken);
        Assert.Equal(adminUser.Id, response.User.Id);
        Assert.Equal("admin@resumebuilder.app", response.User.Email);
        Assert.Equal("Admin", response.User.Role);

        _userRepoMock.Verify(
            r => r.AddRefreshTokenAsync(
                It.Is<RefreshToken>(rt =>
                    rt.UserId == adminUser.Id &&
                    rt.TokenHash == "hash-admin-refresh" &&
                    rt.CreatedAt == FixedUtcNow &&
                    rt.ExpiresAt == FixedUtcNow.AddDays(30)),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(null, "Admin123!")]
    [InlineData("", "Admin123!")]
    [InlineData("   ", "Admin123!")]
    [InlineData("admin@resumebuilder.app", null)]
    [InlineData("admin@resumebuilder.app", "")]
    [InlineData("admin@resumebuilder.app", "   ")]
    public async Task LoginAsync_WhenEmailOrPasswordMissing_ReturnsRequiredFieldsError(
        string? email,
        string? password)
    {
        // Arrange
        var request = new AdminLoginRequest(email, password);

        // Act
        var (response, error) = await _service.LoginAsync(request);

        // Assert
        Assert.Null(response);
        Assert.Equal("Email та пароль є обов'язковими.", error);
        _userRepoMock.Verify(r => r.GetUserByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // TC-015: Missing user, empty PasswordHash, or wrong password returns invalid credentials error.
    [Theory]
    [InlineData(false, null, false)]
    [InlineData(true, "", false)]
    [InlineData(true, "hashed-password", false)]
    public async Task LoginAsync_WhenUserMissingOrPasswordHashEmptyOrPasswordInvalid_ReturnsInvalidCredentialsError(
        bool userExists,
        string? passwordHash,
        bool passwordMatches)
    {
        // Arrange
        User? user = userExists
            ? new User
            {
                Id = Guid.NewGuid(),
                Email = "admin@resumebuilder.app",
                PasswordHash = passwordHash,
                Role = UserRole.Admin
            }
            : null;

        _userRepoMock
            .Setup(r => r.GetUserByEmailAsync("admin@resumebuilder.app", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _passwordHasherMock
            .Setup(h => h.VerifyPassword(It.IsAny<string>(), It.IsAny<string>()))
            .Returns(passwordMatches);

        // Act
        var (response, error) = await _service.LoginAsync(
            new AdminLoginRequest("admin@resumebuilder.app", "WrongPass!"));

        // Assert
        Assert.Null(response);
        Assert.Equal("Невірний email або пароль.", error);
        _jwtGeneratorMock.Verify(g => g.GenerateAccessToken(It.IsAny<User>()), Times.Never);
    }

    // TC-015: Non-admin user with valid password receives access denied error and never gets tokens.
    [Fact]
    public async Task LoginAsync_WhenUserHasRegularUserRole_ReturnsAccessDeniedAndNeverIssuesTokens()
    {
        // Arrange
        var regularUser = new User
        {
            Id = Guid.NewGuid(),
            Email = "user@resumebuilder.app",
            PasswordHash = "valid-hash",
            Role = UserRole.User
        };

        _userRepoMock
            .Setup(r => r.GetUserByEmailAsync("user@resumebuilder.app", It.IsAny<CancellationToken>()))
            .ReturnsAsync(regularUser);

        _passwordHasherMock
            .Setup(h => h.VerifyPassword("User123!", "valid-hash"))
            .Returns(true);

        // Act
        var (response, error) = await _service.LoginAsync(
            new AdminLoginRequest("user@resumebuilder.app", "User123!"));

        // Assert
        Assert.Null(response);
        Assert.Equal("Доступ заборонено. Недостатньо прав.", error);
        _jwtGeneratorMock.Verify(g => g.GenerateAccessToken(It.IsAny<User>()), Times.Never);
        _userRepoMock.Verify(
            r => r.AddRefreshTokenAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        private readonly DateTimeOffset _utcNow = new(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }
}
