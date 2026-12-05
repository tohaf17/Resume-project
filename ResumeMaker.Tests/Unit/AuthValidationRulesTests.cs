using ResumeMaker.Domain.Auth;
using ResumeMaker.Tests.Unit.Fixtures;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public class AuthValidationRulesTests : IClassFixture<DomainTestsFixture>, IDisposable
{
    private readonly DomainTestsFixture _fixture;
    private AuthValidationRules _rules;

    public AuthValidationRulesTests(DomainTestsFixture fixture)
    {
        _fixture = fixture;
        _rules = _fixture.CreateAuthRules();
    }

    public void Dispose()
    {
        _rules = null!;
    }

    [Fact]
    public void IsValidOtpFormat_WhenCodeIsSixDigits_ReturnsTrue()
    {
        // Arrange
        string validCode = _fixture.ValidOtpCode;

        // Act
        bool isValid = _rules.IsValidOtpFormat(validCode);

        // Assert
        Assert.True(isValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12A456")]
    public void IsValidOtpFormat_WhenCodeIsInvalidOrWrongLength_ReturnsFalse(string? invalidCode)
    {
        // Arrange
        var rules = _rules;

        // Act
        bool isValid = rules.IsValidOtpFormat(invalidCode);

        // Assert
        Assert.False(isValid);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(6, true)]
    public void IsOtpAttemptsExceeded_AtBoundaryValues_ReturnsExpectedResult(int attempts, bool expectedExceeded)
    {
        // Arrange
        var rules = _rules;

        // Act
        bool actualExceeded = rules.IsOtpAttemptsExceeded(attempts);

        // Assert
        Assert.Equal(expectedExceeded, actualExceeded);
    }

    [Fact]
    public void IsOtpAttemptsExceeded_WhenAttemptsIsNegative_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        int negativeAttempts = -1;

        // Act
        Action act = () => _rules.IsOtpAttemptsExceeded(negativeAttempts);

        // Assert
        Assert.Throws<ArgumentOutOfRangeException>(act);
    }

    [Fact]
    public void IsRefreshTokenActive_WhenNotRevokedAndExpiresInFuture_ReturnsTrue()
    {
        // Arrange
        DateTime expiresAt = _fixture.BaseUtcNow.AddDays(7);
        DateTime? revokedAt = null;

        // Act
        bool isActive = _rules.IsRefreshTokenActive(expiresAt, revokedAt, _fixture.BaseUtcNow);

        // Assert
        Assert.True(isActive);
    }

    [Fact]
    public void IsRefreshTokenActive_WhenExpiredAtExactUtcNow_ReturnsFalse()
    {
        // Arrange
        DateTime expiresAt = _fixture.BaseUtcNow;
        DateTime? revokedAt = null;

        // Act
        bool isActive = _rules.IsRefreshTokenActive(expiresAt, revokedAt, _fixture.BaseUtcNow);

        // Assert
        Assert.False(isActive);
    }

    [Fact]
    public void IsRefreshTokenActive_WhenExpiredInPast_ReturnsFalse()
    {
        // Arrange
        DateTime expiresAt = _fixture.BaseUtcNow.AddMinutes(-1);
        DateTime? revokedAt = null;

        // Act
        bool isActive = _rules.IsRefreshTokenActive(expiresAt, revokedAt, _fixture.BaseUtcNow);

        // Assert
        Assert.False(isActive);
    }

    [Fact]
    public void IsRefreshTokenActive_WhenTokenIsRevoked_ReturnsFalse()
    {
        // Arrange
        DateTime expiresAt = _fixture.BaseUtcNow.AddDays(7);
        DateTime? revokedAt = _fixture.BaseUtcNow.AddMinutes(-5);

        // Act
        bool isActive = _rules.IsRefreshTokenActive(expiresAt, revokedAt, _fixture.BaseUtcNow);

        // Assert
        Assert.False(isActive);
    }
}