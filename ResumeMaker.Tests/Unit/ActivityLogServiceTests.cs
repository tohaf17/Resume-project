using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Services;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public sealed class ActivityLogServiceTests : IDisposable
{
    private readonly AppDbContext _dbContext;
    private readonly ActivityLogService _service;

    public ActivityLogServiceTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"ActivityLogTests_{Guid.NewGuid():N}").Options;
        _dbContext = new AppDbContext(options);
        _service = new ActivityLogService(_dbContext);
    }

    [Fact]
    public async Task Publish_IsAllowlistedAndIdempotent()
    {
        var eventId = Guid.NewGuid();
        Assert.True(await _service.PublishAsync("ResumeExported", null, null,
            new Dictionary<string, string?> { ["format"] = "pdf", ["secret"] = "should-not-be-stored" }, eventId: eventId));
        Assert.False(await _service.PublishAsync("ResumeExported", null, null, new Dictionary<string, string?>(), eventId: eventId));
        Assert.False(await _service.PublishAsync("NotRegistered", null, null, new Dictionary<string, string?>()));
        var row = await _dbContext.ActivityLogs.SingleAsync();
        Assert.Contains("format", row.EventData);
        Assert.DoesNotContain("secret", row.EventData);
    }

    [Fact]
    public async Task Query_FiltersAndPaginatesInStableOrder()
    {
        await _service.PublishAsync("ResumeExported", null, null, new Dictionary<string, string?> { ["format"] = "pdf" });
        await _service.PublishAsync("PaymentReceived", null, null, new Dictionary<string, string?> { ["status"] = "paid" });
        var result = await _service.GetPageAsync(new ActivityLogQueryRequest(EventType: "ResumeExported", PageSize: 10));
        Assert.Equal(1, result.TotalCount);
        Assert.Single(result.Items);
        Assert.Equal("pdf", result.Items[0].EventData["format"]);
    }

    [Fact]
    public async Task Query_RejectsInvalidFilter()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _service.GetPageAsync(new ActivityLogQueryRequest(EventType: "TokenIssued")));
        await Assert.ThrowsAsync<ArgumentException>(() => _service.GetPageAsync(new ActivityLogQueryRequest(Page: 0)));
    }

    public void Dispose() => _dbContext.Dispose();
}
