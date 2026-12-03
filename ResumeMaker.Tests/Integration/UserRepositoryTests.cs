using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Repositories;
using System.Globalization;
using Xunit;

namespace ResumeMaker.Tests.Integration;

public class UserRepositoryTests : IDisposable
{
    private static readonly DateTime FixedUtcNow = DateTime.SpecifyKind(
        DateTime.Parse("2026-12-01T12:00:00Z", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal),
        DateTimeKind.Utc);

    private readonly SqliteConnection _connection;
    private readonly AppDbContext _context;
    private readonly UserRepository _repository;

    public UserRepositoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new AppDbContext(options);
        _context.Database.EnsureCreated();

        _repository = new UserRepository(_context);
    }

    [Fact]
    public async Task GetUserByEmailAsync_NormalizesCaseAndWhitespace_ReturnsMatchingUser()
    {
        // Arrange
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = "admin@resumebuilder.app",
            PasswordHash = "hash",
            Role = UserRole.Admin,
            CreatedAt = FixedUtcNow
        };
        await _repository.AddUserAsync(user);
        await _repository.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var found = await _repository.GetUserByEmailAsync("  ADMIN@ResumeBuilder.App ");

        // Assert
        Assert.NotNull(found);
        Assert.Equal(user.Id, found.Id);
        Assert.Equal(UserRole.Admin, found.Role);
    }

    [Fact]
    public async Task TryRevokeRefreshTokenAsync_RevokesOnceAndRejectsSecondAttempt()
    {
        // Arrange
        var user = new User
        {
            Id = Guid.NewGuid(),
            TelegramUserId = 445566L,
            Role = UserRole.User,
            CreatedAt = FixedUtcNow
        };
        var token = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = "HASH_12345",
            CreatedAt = FixedUtcNow,
            ExpiresAt = FixedUtcNow.AddDays(7),
            RevokedAt = null
        };
        await _repository.AddUserAsync(user);
        await _repository.AddRefreshTokenAsync(token);
        await _repository.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var firstRevoke = await _repository.TryRevokeRefreshTokenAsync("HASH_12345", FixedUtcNow.AddMinutes(5));
        var secondRevoke = await _repository.TryRevokeRefreshTokenAsync("HASH_12345", FixedUtcNow.AddMinutes(6));

        // Assert
        Assert.True(firstRevoke);
        Assert.False(secondRevoke);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Close();
        _connection.Dispose();
    }
}
