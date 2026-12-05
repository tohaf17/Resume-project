using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Services;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public sealed class AdminTemplateServiceTests : IDisposable
{
    private readonly string _storageRoot = Path.Combine(Path.GetTempPath(), $"template-tests-{Guid.NewGuid():N}");
    private readonly AppDbContext _dbContext;
    private readonly AdminTemplateService _service;

    public AdminTemplateServiceTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"AdminTemplateTests_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _dbContext = new AppDbContext(options);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["BlobStorage:RootPath"] = _storageRoot,
                ["BlobStorage:SigningKey"] = "test-template-signing-key-2026"
            })
            .Build();
        var blobStorage = new LocalPrivateBlobStorageService(configuration);
        _service = new AdminTemplateService(_dbContext, blobStorage, TimeProvider.System);
    }

    [Fact]
    public async Task CreateAsync_ValidatesLayoutAndPreview_AndCreatesUnpublishedTemplate()
    {
        var result = await _service.CreateAsync(
            new CreateAdminTemplateRequest(
                "Executive",
                "executive",
                "Classic layout",
                "Business",
                true,
                "executive-v1"),
            new MemoryStream("{\"schemaVersion\":1,\"columns\":1,\"blocks\":[]}"u8.ToArray()),
            "application/json",
            new MemoryStream(PngBytes()),
            "image/png");

        Assert.Null(result.Error);
        Assert.NotNull(result.Response);
        Assert.False(result.Response!.IsPublished);
        Assert.Equal($"/api/templates/{result.Response.Id}/preview", result.Response.PreviewUrl);

        var stored = await _dbContext.ResumeTemplates.SingleAsync();
        Assert.NotEqual(string.Empty, stored.LayoutBlobKey);
        Assert.NotEqual(string.Empty, stored.PreviewBlobKey);

        var page = await _service.GetPageAsync(1, 20, isPublished: false, category: "Business");
        Assert.Equal(1, page.TotalCount);
        Assert.Single(page.Items);
        Assert.Equal("executive", page.Items[0].Slug);
    }

    [Fact]
    public async Task CreateAsync_RejectsUnknownLayoutKeysAndInvalidPreview()
    {
        var invalidLayout = await _service.CreateAsync(
            new CreateAdminTemplateRequest("Bad", "bad", "Bad", "Business", false, "classic-v1"),
            new MemoryStream("{\"script\":\"alert(1)\"}"u8.ToArray()),
            "application/json",
            new MemoryStream([1, 2, 3]),
            "image/png");

        Assert.Null(invalidLayout.Response);
        Assert.Contains("недозволений ключ", invalidLayout.Error);

        var invalidPreview = await _service.CreateAsync(
            new CreateAdminTemplateRequest("Bad", "bad", "Bad", "Business", false, "classic-v1"),
            new MemoryStream("{}"u8.ToArray()),
            "application/json",
            new MemoryStream([1, 2, 3]),
            "image/png");

        Assert.Null(invalidPreview.Response);
        Assert.Contains("magic bytes", invalidPreview.Error);
    }

    [Fact]
    public async Task UpdateAsync_RequiresReadyRendererForPublishing_AndDeleteRejectsUsedTemplate()
    {
        var created = await CreateAsync("custom-renderer");
        var notReady = await _service.UpdateAsync(
            created.Id,
            new UpdateAdminTemplateRequest(
                created.Name,
                created.Description,
                created.Category,
                created.IsPremium,
                true,
                true,
                "custom-renderer",
                "AA=="));

        Assert.Equal("TEMPLATE_NOT_READY", notReady.Error);

        _dbContext.Resumes.Add(new Resume
        {
            Id = Guid.NewGuid(),
            TemplateId = created.Id,
            UserId = Guid.NewGuid(),
            Title = "Uses template",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });
        await _dbContext.SaveChangesAsync();

        var deleted = await _service.DeleteAsync(created.Id);
        Assert.True(deleted.Found);
        Assert.True(deleted.InUse);
        Assert.Equal("TEMPLATE_IN_USE", deleted.Error);
    }

    [Fact]
    public async Task DeleteAsync_WhenTemplateIsUnused_AtomicallyQueuesBlobCleanup()
    {
        var created = await CreateAsync("classic-v1");

        var deleted = await _service.DeleteAsync(created.Id);

        Assert.True(deleted.Found);
        Assert.False(deleted.InUse);
        var cleanup = await _dbContext.TemplateBlobCleanupOutbox.SingleAsync();
        Assert.Equal(created.Id, cleanup.TemplateId);
        Assert.Null(cleanup.ProcessedAt);
        Assert.False(await _dbContext.ResumeTemplates.AnyAsync(t => t.Id == created.Id));
    }

    private async Task<ResumeMaker.Application.DTOs.Responses.AdminTemplateResponse> CreateAsync(string rendererKey)
    {
        var result = await _service.CreateAsync(
            new CreateAdminTemplateRequest("Executive", "executive", "Classic layout", "Business", false, rendererKey),
            new MemoryStream("{\"schemaVersion\":1}"u8.ToArray()),
            "application/json",
            new MemoryStream(PngBytes()),
            "image/png");
        Assert.NotNull(result.Response);
        return result.Response!;
    }

    private static byte[] PngBytes() => [137, 80, 78, 71, 13, 10, 26, 10];

    public void Dispose()
    {
        _dbContext.Dispose();
        if (Directory.Exists(_storageRoot))
            Directory.Delete(_storageRoot, recursive: true);
    }
}
