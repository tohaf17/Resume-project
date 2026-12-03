using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ResumeMaker.Application.Interfaces.Repositories;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure;
using ResumeMaker.Infrastructure.Services;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public class AuthInfrastructureServicesTests
{
    private static readonly DateTime FixedUtcNow = DateTime.SpecifyKind(
        DateTime.Parse("2026-12-01T12:00:00Z", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal),
        DateTimeKind.Utc);

    [Fact]
    public void JwtTokenGenerator_GenerateAccessToken_IncludesTelegramAndEmailClaims()
    {
        // Arrange
        var options = Options.Create(new JwtOptions
        {
            Key = "super-secret-signing-key-with-at-least-32-chars",
            Issuer = "ResumeMaker.API",
            Audience = "ResumeMaker.Client",
            AccessTokenExpirationMinutes = 15,
            RefreshTokenExpirationDays = 30
        });
        var generator = new JwtTokenGenerator(options, new FixedTimeProvider(FixedUtcNow));
        var user = new User
        {
            Id = Guid.NewGuid(),
            TelegramUserId = 123456789L,
            TelegramUsername = "ivan_dev",
            Email = "admin@resumebuilder.app",
            PhoneNumber = "+380501234567",
            TariffPlanId = Guid.NewGuid(),
            Role = UserRole.Admin,
            CreatedAt = FixedUtcNow
        };

        // Act
        var jwtString = generator.GenerateAccessToken(user);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(jwtString);

        // Assert
        Assert.Equal("ResumeMaker.API", jwt.Issuer);
        Assert.Contains("ResumeMaker.Client", jwt.Audiences);
        Assert.Equal(FixedUtcNow.AddMinutes(15), jwt.ValidTo);
        Assert.Contains(jwt.Claims, c => c.Type == ClaimTypes.Role && c.Value == "Admin");
        Assert.Contains(jwt.Claims, c => c.Type == "telegram_id" && c.Value == "123456789");
        Assert.Contains(jwt.Claims, c => c.Type == "telegram_username" && c.Value == "ivan_dev");
        Assert.Contains(jwt.Claims, c => c.Type == JwtRegisteredClaimNames.Email && c.Value == "admin@resumebuilder.app");
        Assert.Equal("+380501234567", user.PhoneNumber);
        Assert.NotNull(user.TariffPlanId);
    }

    [Fact]
    public void JwtTokenGenerator_GenerateRefreshToken_ProducesValidSha256HashAndExpiry()
    {
        // Arrange
        var options = Options.Create(new JwtOptions
        {
            Key = "super-secret-signing-key-with-at-least-32-chars",
            Issuer = "ResumeMaker.API",
            Audience = "ResumeMaker.Client",
            AccessTokenExpirationMinutes = 15,
            RefreshTokenExpirationDays = 30
        });
        var generator = new JwtTokenGenerator(options, new FixedTimeProvider(FixedUtcNow));

        // Act
        var (rawToken, tokenHash, expiresAt) = generator.GenerateRefreshToken();
        var expectedHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

        // Assert
        Assert.False(string.IsNullOrWhiteSpace(rawToken));
        Assert.Equal(expectedHash, tokenHash);
        Assert.Equal(FixedUtcNow.AddDays(30), expiresAt);
    }

    [Fact]
    public void BcryptPasswordHasher_HashesAndVerifiesMatchingAndMismatchedPasswords()
    {
        // Arrange
        var hasher = new BcryptPasswordHasher();

        // Act
        var hash = hasher.HashPassword("Admin123!");
        var valid = hasher.VerifyPassword("Admin123!", hash);
        var invalid = hasher.VerifyPassword("WrongPass!", hash);

        // Assert
        Assert.False(string.IsNullOrWhiteSpace(hash));
        Assert.True(valid);
        Assert.False(invalid);
    }

    [Fact]
    public void AddInfrastructure_RegistersCoreRepositoriesAndServices()
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Server=(localdb)\\mssqllocaldb;Database=TestDb;Trusted_Connection=True;"
            })
            .Build();

        // Act
        services.AddInfrastructure(configuration);

        // Assert
        Assert.Contains(services, d => d.ServiceType == typeof(IUserRepository));
        Assert.Contains(services, d => d.ServiceType == typeof(ITelegramAuthRepository));
        Assert.Contains(services, d => d.ServiceType == typeof(IAdminAuthService));
        Assert.Contains(services, d => d.ServiceType == typeof(ITelegramAuthService));
        Assert.Contains(services, d => d.ServiceType == typeof(ILandingService));
        Assert.Contains(services, d => d.ServiceType == typeof(IJwtTokenGenerator));
        Assert.Contains(services, d => d.ServiceType == typeof(IPasswordHasher));
        Assert.Contains(services, d => d.ServiceType == typeof(ITelegramMessageSender));
        Assert.Contains(services, d => d.ServiceType == typeof(TimeProvider));
    }

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        private readonly DateTimeOffset _utcNow = new(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }
}
