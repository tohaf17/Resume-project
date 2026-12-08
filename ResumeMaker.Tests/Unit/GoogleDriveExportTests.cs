using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Application.DTOs.Integrations;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Services;
using ResumeMaker.Tests.Support;
using Xunit;

namespace ResumeMaker.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class GoogleDriveExportTests : IDisposable
{
    private readonly AppDbContext _db = TestDb.CreateInMemory();
    private readonly Mock<IResumeExportQueue> _queue = new();
    private readonly Mock<IBlobStorageService> _blobs = new();
    private readonly Mock<IEntitlementService> _entitlements = new();
    private readonly Mock<IOAuthIntegrationService> _integrationService = new();
    private readonly Mock<IOAuthProviderClient> _providerClient = new();
    private readonly Mock<IResumeDocumentGenerator> _pdfGenerator = new();
    private readonly Mock<IActivityLogService> _activity = new();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _resumeId = Guid.NewGuid();

    public GoogleDriveExportTests()
    {
        _db.Resumes.Add(new Resume
        {
            Id = _resumeId,
            UserId = _userId,
            TemplateId = Guid.NewGuid(),
            Title = "CV / Engineer",
            ContentJson = """{"personalInfo":{"fullName":"Ivan"}}""",
            UpdatedAt = DateTime.UtcNow
        });
        _db.SaveChanges();

        _integrationService
            .Setup(s => s.GetValidUserAccessTokenAsync(_userId, IntegrationProvider.GoogleDrive, It.IsAny<CancellationToken>()))
            .ReturnsAsync((new IntegrationToken { Id = Guid.NewGuid(), UserId = _userId, Provider = IntegrationProvider.GoogleDrive }, "gd-access"));
        _entitlements
            .Setup(e => e.HasFeatureAsync(_userId, "EXPORT_DOCX", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _pdfGenerator.SetupGet(g => g.Format).Returns(ExportFormat.Pdf);
        _pdfGenerator
            .Setup(g => g.GenerateAsync(It.IsAny<ExportSnapshot>(), It.IsAny<Stream?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("%PDF-1.7 test"u8.ToArray());
        _activity
            .Setup(a => a.PublishAsync(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
    }

    public void Dispose() => _db.Dispose();

    private ResumeExportService CreateService() =>
        new(_db, _queue.Object, _blobs.Object, _entitlements.Object, _integrationService.Object);

    [Fact]
    public async Task EnqueueGoogleDrive_IsIdempotentAndRejectsFormatConflictOnSameKey()
    {
        var service = CreateService();

        var first = await service.EnqueueGoogleDriveExportAsync(_userId, _resumeId, ExportFormat.Pdf, "key-1");
        var repeated = await service.EnqueueGoogleDriveExportAsync(_userId, _resumeId, ExportFormat.Pdf, "key-1");

        Assert.NotNull(first);
        Assert.Equal(first!.JobId, repeated!.JobId);
        _queue.Verify(q => q.EnqueueAsync(first.JobId, It.IsAny<CancellationToken>()), Times.Once);

        var conflict = await Assert.ThrowsAsync<IntegrationConflictException>(() =>
            service.EnqueueGoogleDriveExportAsync(_userId, _resumeId, ExportFormat.Docx, "key-1"));
        Assert.Equal("IDEMPOTENCY_KEY_CONFLICT", conflict.ErrorCode);
    }

    [Fact]
    public async Task EnqueueGoogleDrive_DocxWithoutEntitlement_ThrowsFeatureNotAvailable()
    {
        _entitlements.Setup(e => e.HasFeatureAsync(_userId, "EXPORT_DOCX", It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var service = CreateService();

        var ex = await Assert.ThrowsAsync<FeatureNotAvailableException>(() =>
            service.EnqueueGoogleDriveExportAsync(_userId, _resumeId, ExportFormat.Docx, "key-docx"));
        Assert.Equal("EXPORT_DOCX", ex.FeatureCode);
    }

    [Fact]
    public async Task EnqueueGoogleDrive_ForeignOrMissingResume_ReturnsNull()
    {
        var service = CreateService();
        Assert.Null(await service.EnqueueGoogleDriveExportAsync(Guid.NewGuid(), _resumeId, ExportFormat.Pdf, "k"));
        Assert.Null(await service.EnqueueGoogleDriveExportAsync(_userId, Guid.NewGuid(), ExportFormat.Pdf, "k"));
    }

    [Fact]
    public async Task WorkerProcessJob_GoogleDrive_UploadsFileAndPopulatesStatusResponse()
    {
        var jobId = Guid.NewGuid();
        _db.ExportJobs.Add(new ExportJob
        {
            Id = jobId,
            ResumeId = _resumeId,
            UserId = _userId,
            Format = ExportFormat.Pdf,
            Destination = ExportDestination.GoogleDrive,
            IdempotencyKey = "idem-1",
            Status = ExportStatus.Queued,
            SnapshotJson = JsonSerializer.Serialize(new ExportSnapshot { ResumeId = _resumeId, Title = "Ivan:CV" }),
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();

        _providerClient
            .Setup(p => p.FindGoogleDriveFileByJobIdAsync("gd-access", jobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((GoogleDriveUploadResult?)null);
        _providerClient
            .Setup(p => p.UploadGoogleDriveFileAsync("gd-access", It.Is<string>(n => n.EndsWith(".pdf")), "application/pdf", It.IsAny<byte[]>(), jobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoogleDriveUploadResult("drive-123", "https://drive.google.com/file/d/drive-123/view"));

        // Exercise worker with a relational SQLite context because ProcessJobAsync uses ExecuteUpdateAsync
        var (conn, sqliteOptions) = TestDb.CreateSqlite();
        using var _ = conn;
        await using (var setupDb = new AppDbContext(sqliteOptions))
        {
            setupDb.Users.Add(new User { Id = _userId, Role = UserRole.User, CreatedAt = DateTime.UtcNow });
            setupDb.ResumeTemplates.Add(new ResumeTemplate
            {
                Id = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
                Name = "T",
                Slug = "t-gd",
                Description = "d",
                Category = "c",
                PreviewImageUrl = "/",
                StructureSchemaJson = "{}",
                RendererKey = "r",
                IsActive = true,
                IsPublished = true
            });
            setupDb.Resumes.Add(new Resume
            {
                Id = _resumeId,
                UserId = _userId,
                TemplateId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
                Title = "Ivan CV",
                ContentJson = """{"personalInfo":{"fullName":"Ivan"}}""",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            setupDb.ExportJobs.Add(new ExportJob
            {
                Id = jobId,
                ResumeId = _resumeId,
                UserId = _userId,
                Format = ExportFormat.Pdf,
                Destination = ExportDestination.GoogleDrive,
                IdempotencyKey = "idem-1",
                Status = ExportStatus.Queued,
                SnapshotJson = JsonSerializer.Serialize(new ExportSnapshot { ResumeId = _resumeId, Title = "Ivan CV" }),
                CreatedAt = DateTime.UtcNow
            });
            await setupDb.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        services.AddScoped(_ => new AppDbContext(sqliteOptions));
        services.AddSingleton(_pdfGenerator.Object);
        services.AddSingleton(_integrationService.Object);
        services.AddSingleton(_providerClient.Object);
        services.AddSingleton(_activity.Object);
        await using var sp = services.BuildServiceProvider();

        var worker = new ResumeExportWorker(sp.GetRequiredService<IServiceScopeFactory>(), _queue.Object, _blobs.Object, NullLogger<ResumeExportWorker>.Instance);
        await worker.ProcessJobAsync(jobId, CancellationToken.None);

        await using var checkDb = new AppDbContext(sqliteOptions);
        var exportService = new ResumeExportService(checkDb, _queue.Object, _blobs.Object);
        var status = await exportService.GetJobStatusAsync(_userId, _resumeId, jobId);

        Assert.NotNull(status);
        Assert.Equal("Completed", status!.Status);
        Assert.Equal("GoogleDrive", status.Destination);
        Assert.Equal("drive-123", status.DriveFileId);
        Assert.Equal("https://drive.google.com/file/d/drive-123/view", status.WebViewLink);
    }

    [Fact]
    public async Task WorkerProcessJob_WhenDriveFileAlreadyExistsForJob_DoesNotUploadDuplicate()
    {
        var (conn, sqliteOptions) = TestDb.CreateSqlite();
        using var _ = conn;
        var jobId = Guid.NewGuid();

        await using (var setupDb = new AppDbContext(sqliteOptions))
        {
            setupDb.Users.Add(new User { Id = _userId, Role = UserRole.User, CreatedAt = DateTime.UtcNow });
            setupDb.ResumeTemplates.Add(new ResumeTemplate
            {
                Id = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"),
                Name = "T",
                Slug = "t-gd-2",
                Description = "d",
                Category = "c",
                PreviewImageUrl = "/",
                StructureSchemaJson = "{}",
                RendererKey = "r",
                IsActive = true,
                IsPublished = true
            });
            setupDb.Resumes.Add(new Resume
            {
                Id = _resumeId,
                UserId = _userId,
                TemplateId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"),
                Title = "CV",
                ContentJson = "{}",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            setupDb.ExportJobs.Add(new ExportJob
            {
                Id = jobId,
                ResumeId = _resumeId,
                UserId = _userId,
                Format = ExportFormat.Pdf,
                Destination = ExportDestination.GoogleDrive,
                IdempotencyKey = "idem-2",
                Status = ExportStatus.Queued,
                SnapshotJson = JsonSerializer.Serialize(new ExportSnapshot { ResumeId = _resumeId, Title = "CV" }),
                CreatedAt = DateTime.UtcNow
            });
            await setupDb.SaveChangesAsync();
        }

        _providerClient
            .Setup(p => p.FindGoogleDriveFileByJobIdAsync("gd-access", jobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoogleDriveUploadResult("existing-file", "https://drive.google.com/file/d/existing-file/view"));

        var services = new ServiceCollection();
        services.AddScoped(_ => new AppDbContext(sqliteOptions));
        services.AddSingleton(_pdfGenerator.Object);
        services.AddSingleton(_integrationService.Object);
        services.AddSingleton(_providerClient.Object);
        await using var sp = services.BuildServiceProvider();

        var worker = new ResumeExportWorker(sp.GetRequiredService<IServiceScopeFactory>(), _queue.Object, _blobs.Object, NullLogger<ResumeExportWorker>.Instance);
        await worker.ProcessJobAsync(jobId, CancellationToken.None);

        _providerClient.Verify(
            p => p.UploadGoogleDriveFileAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task WorkerProcessJob_WhenReconnectRequired_FailsPermanentlyWithoutRetry()
    {
        var (conn, sqliteOptions) = TestDb.CreateSqlite();
        using var _ = conn;
        var jobId = Guid.NewGuid();

        await using (var setupDb = new AppDbContext(sqliteOptions))
        {
            setupDb.Users.Add(new User { Id = _userId, Role = UserRole.User, CreatedAt = DateTime.UtcNow });
            setupDb.ResumeTemplates.Add(new ResumeTemplate
            {
                Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee"),
                Name = "T",
                Slug = "t-gd-3",
                Description = "d",
                Category = "c",
                PreviewImageUrl = "/",
                StructureSchemaJson = "{}",
                RendererKey = "r",
                IsActive = true,
                IsPublished = true
            });
            setupDb.Resumes.Add(new Resume
            {
                Id = _resumeId,
                UserId = _userId,
                TemplateId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee"),
                Title = "CV",
                ContentJson = "{}",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            setupDb.ExportJobs.Add(new ExportJob
            {
                Id = jobId,
                ResumeId = _resumeId,
                UserId = _userId,
                Format = ExportFormat.Pdf,
                Destination = ExportDestination.GoogleDrive,
                IdempotencyKey = "idem-3",
                Status = ExportStatus.Queued,
                SnapshotJson = JsonSerializer.Serialize(new ExportSnapshot { ResumeId = _resumeId, Title = "CV" }),
                CreatedAt = DateTime.UtcNow
            });
            await setupDb.SaveChangesAsync();
        }

        _integrationService
            .Setup(s => s.GetValidUserAccessTokenAsync(_userId, IntegrationProvider.GoogleDrive, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IntegrationConflictException("INTEGRATION_RECONNECT_REQUIRED", "Reconnect Drive"));

        var services = new ServiceCollection();
        services.AddScoped(_ => new AppDbContext(sqliteOptions));
        services.AddSingleton(_pdfGenerator.Object);
        services.AddSingleton(_integrationService.Object);
        services.AddSingleton(_providerClient.Object);
        await using var sp = services.BuildServiceProvider();

        var worker = new ResumeExportWorker(sp.GetRequiredService<IServiceScopeFactory>(), _queue.Object, _blobs.Object, NullLogger<ResumeExportWorker>.Instance);
        await worker.ProcessJobAsync(jobId, CancellationToken.None);

        await using var verifyDb = new AppDbContext(sqliteOptions);
        var failed = await verifyDb.ExportJobs.SingleAsync(j => j.Id == jobId);
        Assert.Equal(ExportStatus.Failed, failed.Status);
        Assert.Equal("INTEGRATION_RECONNECT_REQUIRED", failed.ErrorCode);
        _queue.Verify(q => q.EnqueueAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
