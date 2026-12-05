using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Services;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public sealed class AccountDeletionServiceTests : IDisposable
{
    private readonly AppDbContext _dbContext;
    private readonly TestTimeProvider _timeProvider;
    private readonly AccountDeletionService _service;
    private readonly Guid _userId = Guid.NewGuid();

    public AccountDeletionServiceTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"AccountDeletionTests_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _dbContext = new AppDbContext(options);
        _timeProvider = new TestTimeProvider(DateTimeOffset.UtcNow);
        _service = new AccountDeletionService(_dbContext, _timeProvider);

        _dbContext.Users.Add(new User
        {
            Id = _userId,
            Role = ResumeMaker.Domain.Enums.UserRole.User,
            CreatedAt = _timeProvider.GetUtcNow().UtcDateTime
        });
        _dbContext.SaveChanges();
    }

    [Fact]
    public async Task ScheduleDeletion_ReturnsShortLivedStatusToken_AndTokenReadsOnlyItsRequest()
    {
        var result = await _service.ScheduleDeletionAsync(
            _userId,
            new DeleteAccountRequest(AccountDeletionService.RequiredPhrase));

        Assert.Null(result.Error);
        Assert.NotNull(result.Response);
        Assert.False(string.IsNullOrWhiteSpace(result.Response!.StatusAccessToken));

        var persisted = await _dbContext.AccountDeletionRequests.SingleAsync();
        Assert.NotEqual(result.Response.StatusAccessToken, persisted.StatusAccessTokenHash);
        Assert.Equal(
            _timeProvider.GetUtcNow().UtcDateTime.Add(AccountDeletionService.StatusAccessTokenLifetime),
            persisted.StatusAccessTokenExpiresAt);

        var status = await _service.GetStatusByRequestIdAsync(
            result.Response.RequestId,
            result.Response.StatusAccessToken);

        Assert.NotNull(status);
        Assert.Equal("DeletionScheduled", status!.Status);
        Assert.Null(status.StatusAccessToken);

        var foreignRequest = Guid.NewGuid();
        Assert.Null(await _service.GetStatusByRequestIdAsync(foreignRequest, result.Response.StatusAccessToken));
    }

    [Fact]
    public async Task GetStatus_RejectsMissingWrongAndExpiredTokens()
    {
        var result = await _service.ScheduleDeletionAsync(
            _userId,
            new DeleteAccountRequest(AccountDeletionService.RequiredPhrase));

        Assert.NotNull(result.Response);
        var requestId = result.Response!.RequestId;

        Assert.Null(await _service.GetStatusByRequestIdAsync(requestId, null));
        Assert.Null(await _service.GetStatusByRequestIdAsync(requestId, "wrong-token"));

        _timeProvider.Advance(AccountDeletionService.StatusAccessTokenLifetime);

        Assert.Null(await _service.GetStatusByRequestIdAsync(requestId, result.Response.StatusAccessToken));
    }

    public void Dispose() => _dbContext.Dispose();

    private sealed class TestTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan duration) => _utcNow = _utcNow.Add(duration);
    }
}
