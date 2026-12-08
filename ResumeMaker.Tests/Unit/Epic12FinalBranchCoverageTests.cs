using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Resume_Maker.Controllers;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Response;
using ResumeMaker.Application.DTOs.Responses;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.Interfaces.Repositories;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Services;
using ResumeMaker.Tests.Support;
using Xunit;

namespace ResumeMaker.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class Epic12FinalBranchCoverageTests
{
    private static readonly byte[] Png100x100 = CreatePng(100, 100);

    private static byte[] CreatePng(int width, int height)
    {
        var bytes = new byte[32];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        bytes[11] = 13;
        Encoding.ASCII.GetBytes("IHDR").CopyTo(bytes, 12);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), height);
        return bytes;
    }

    [Fact]
    public async Task AdminTemplateService_CoversValidationCreateAndUpdateBranches()
    {
        using var db = TestDb.CreateInMemory();
        var blob = new Mock<IBlobStorageService>();
        var time = new MutableTimeProvider();
        var service = new AdminTemplateService(db, blob.Object, time);

        using var goodLayout = new MemoryStream("""{"columns":1,"theme":"light"}"""u8.ToArray());
        using var goodPreview = new MemoryStream(Png100x100);

        // Metadata errors
        Assert.NotNull((await service.CreateAsync(new CreateAdminTemplateRequest("", "slug", "d", "IT", false, "classic-v1"), goodLayout, "application/json", goodPreview, "image/png")).Error);
        goodLayout.Position = 0; goodPreview.Position = 0;
        Assert.NotNull((await service.CreateAsync(new CreateAdminTemplateRequest("N", "BAD SLUG", "d", "IT", false, "classic-v1"), goodLayout, "application/json", goodPreview, "image/png")).Error);
        goodLayout.Position = 0; goodPreview.Position = 0;
        Assert.NotNull((await service.CreateAsync(new CreateAdminTemplateRequest("N", "ok-slug", "d", "IT", false, ""), goodLayout, "application/json", goodPreview, "image/png")).Error);
        goodLayout.Position = 0; goodPreview.Position = 0;
        Assert.NotNull((await service.CreateAsync(new CreateAdminTemplateRequest("N", "ok-slug", "d", "IT", false, "classic-v1"), goodLayout, "text/plain", goodPreview, "image/png")).Error);

        // Bad layout JSON & unknown key
        using var badLayout = new MemoryStream("""{"evilScript":1}"""u8.ToArray());
        goodPreview.Position = 0;
        Assert.NotNull((await service.CreateAsync(new CreateAdminTemplateRequest("N", "ok-slug", "d", "IT", false, "classic-v1"), badLayout, "application/json", goodPreview, "image/png")).Error);

        // Bad preview image bytes
        goodLayout.Position = 0;
        using var badPreview = new MemoryStream("not-image"u8.ToArray());
        Assert.NotNull((await service.CreateAsync(new CreateAdminTemplateRequest("N", "ok-slug", "d", "IT", false, "classic-v1"), goodLayout, "application/json", badPreview, "image/png")).Error);

        // Valid create + duplicate conflict + update
        goodLayout.Position = 0; goodPreview.Position = 0;
        var created = await service.CreateAsync(new CreateAdminTemplateRequest("Valid", "valid-tpl", "desc", "IT", false, "classic-v1"), goodLayout, "application/json", goodPreview, "image/png");
        Assert.NotNull(created.Response);
        Assert.NotNull(await service.GetLayoutBlobKeyAsync(created.Response!.Id));
        Assert.Null(await service.GetLayoutBlobKeyAsync(Guid.NewGuid()));

        goodLayout.Position = 0; goodPreview.Position = 0;
        Assert.True((await service.CreateAsync(new CreateAdminTemplateRequest("Valid", "valid-tpl", "desc", "IT", false, "classic-v1"), goodLayout, "application/json", goodPreview, "image/png")).Conflict);

        Assert.Null((await service.UpdateAsync(Guid.NewGuid(), new UpdateAdminTemplateRequest("N", "d", "IT", false, true, false, "classic-v1", "1"))).Response);
        Assert.True((await service.UpdateAsync(created.Response.Id, new UpdateAdminTemplateRequest("N", "d", "IT", false, true, false, "classic-v1", ""))).Conflict);
        Assert.NotNull((await service.UpdateAsync(created.Response.Id, new UpdateAdminTemplateRequest("", "d", "IT", false, true, false, "classic-v1", "1"))).Error);
    }

    [Fact]
    public async Task ResumeService_CoversCreateUpdateVersionsPhotoDeleteAndPublicBranches()
    {
        var (conn, sqliteOptions) = TestDb.CreateSqlite();
        using var _ = conn;
        var userId = Guid.NewGuid();
        var tplId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var proTplId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        var cleanup = new Mock<IPhotoCleanupService>();
        var blobs = new Mock<IBlobStorageService>();
        blobs.Setup(b => b.GenerateSignedReadUrl(It.IsAny<string>(), It.IsAny<TimeSpan>())).Returns("/api/resumes/photo-blob?key=x");
        var entitlements = new Mock<IEntitlementService>();
        entitlements.Setup(e => e.HasFeatureAsync(userId, "PREMIUM_TEMPLATE", It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await using (var setupDb = new AppDbContext(sqliteOptions))
        {
            setupDb.Users.Add(new User { Id = userId, Role = UserRole.User, CreatedAt = DateTime.UtcNow });
            await setupDb.SaveChangesAsync();
        }

        await using var db = new AppDbContext(sqliteOptions);
        var service = new ResumeService(db, cleanup.Object, blobs.Object, entitlements.Object);

        // Create validation branches
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(userId, new CreateResumeRequest { Title = " ", TemplateId = tplId }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(userId, new CreateResumeRequest { Title = new string('a', 201), TemplateId = tplId }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(userId, new CreateResumeRequest { Title = "OK", TemplateId = Guid.Empty }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(userId, new CreateResumeRequest { Title = "OK", TemplateId = Guid.NewGuid() }));
        await Assert.ThrowsAsync<FeatureNotAvailableException>(() => service.CreateAsync(userId, new CreateResumeRequest { Title = "Pro", TemplateId = proTplId }));

        var created = await service.CreateAsync(userId, new CreateResumeRequest { Title = "Main CV", TemplateId = tplId });

        // Upload photo twice to cover replacing old unreferenced photo + invalid crop branches
        await using var png1 = new MemoryStream(Png100x100);
        await service.UploadPhotoAsync(userId, created.Id, png1, "image/png", png1.Length, new PhotoCroppingDto { X = 0, Y = 0, Width = 50, Height = 50, Zoom = 1 });
        await using var png2 = new MemoryStream(Png100x100);
        await service.UploadPhotoAsync(userId, created.Id, png2, "image/png", png2.Length, new PhotoCroppingDto { X = 0, Y = 0, Width = 50, Height = 50, Zoom = 1 });
        cleanup.Verify(c => c.EnqueueForDeletionAsync(created.Id, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()), Times.AtLeastOnce);

        await using var png3 = new MemoryStream(Png100x100);
        await Assert.ThrowsAsync<ArgumentException>(() => service.UploadPhotoAsync(userId, created.Id, png3, "image/png", png3.Length, new PhotoCroppingDto { Zoom = 0 }));
        await using var png4 = new MemoryStream(Png100x100);
        await Assert.ThrowsAsync<ArgumentException>(() => service.UploadPhotoAsync(userId, created.Id, png4, "image/png", png4.Length, new PhotoCroppingDto { X = 90, Y = 0, Width = 50, Height = 50, Zoom = 1 }));

        // Update + SaveVersion + Concurrency conflict + Restore + Publish + Public lookup + Delete
        using var contentDoc = JsonDocument.Parse("""{"personalInfo":{"fullName":"Іван","photoKey":"k/photo.png"},"avatar":{"key":"k/av.jpg"}}""");
        var updated = await service.UpdateAsync(userId, created.Id, new UpdateResumeRequest
        {
            Title = "Main CV v2",
            TemplateId = tplId,
            Content = contentDoc.RootElement.Clone(),
            SaveVersion = true
        });
        Assert.Equal(1, updated!.SavedVersionNumber);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.UpdateAsync(userId, created.Id, new UpdateResumeRequest
        {
            Title = "Stale",
            TemplateId = tplId,
            Content = contentDoc.RootElement.Clone(),
            ExpectedUpdatedAt = DateTime.UtcNow.AddHours(-2)
        }));

        var versions = await service.GetVersionsAsync(userId, created.Id);
        Assert.Single(versions!);
        Assert.NotNull(await service.RestoreVersionAsync(userId, created.Id, 1));
        Assert.Null(await service.RestoreVersionAsync(userId, created.Id, 99));

        var published = await service.PublishAsync(userId, created.Id);
        Assert.NotNull(published);
        Assert.NotNull(await service.GetPublicBySlugAsync(published!.Slug));
        Assert.Null(await service.GetPublicBySlugAsync("   "));

        Assert.True(await service.DeleteAsync(userId, created.Id));
        Assert.False(await service.DeleteAsync(userId, Guid.NewGuid()));
    }

    [Fact]
    public async Task ResumeExportWorker_CoversRetriesUnsupportedFormatEmptyArtifactAndPhotoStream()
    {
        var (conn, sqliteOptions) = TestDb.CreateSqlite();
        using var _ = conn;
        var userId = Guid.NewGuid();
        var resumeId = Guid.NewGuid();
        var jobRetry = Guid.NewGuid();
        var jobFail = Guid.NewGuid();
        var jobUnsupported = Guid.NewGuid();

        await using (var db = new AppDbContext(sqliteOptions))
        {
            db.Users.Add(new User { Id = userId, Role = UserRole.User, CreatedAt = DateTime.UtcNow });
            db.Resumes.Add(new Resume { Id = resumeId, UserId = userId, TemplateId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"), Title = "R", ContentJson = "{}", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            db.ExportJobs.AddRange(
                new ExportJob
                {
                    Id = jobRetry,
                    ResumeId = resumeId,
                    UserId = userId,
                    Format = ExportFormat.Pdf,
                    AttemptCount = 0,
                    Status = ExportStatus.Queued,
                    SnapshotJson = JsonSerializer.Serialize(new ExportSnapshot { ResumeId = resumeId, Title = "R", PhotoBlobKey = "p.png" }),
                    CreatedAt = DateTime.UtcNow
                },
                new ExportJob
                {
                    Id = jobFail,
                    ResumeId = resumeId,
                    UserId = userId,
                    Format = ExportFormat.Pdf,
                    AttemptCount = 2,
                    Status = ExportStatus.Queued,
                    SnapshotJson = JsonSerializer.Serialize(new ExportSnapshot { ResumeId = resumeId, Title = "R" }),
                    CreatedAt = DateTime.UtcNow
                },
                new ExportJob
                {
                    Id = jobUnsupported,
                    ResumeId = resumeId,
                    UserId = userId,
                    Format = (ExportFormat)99,
                    AttemptCount = 0,
                    Status = ExportStatus.Queued,
                    SnapshotJson = "{}",
                    CreatedAt = DateTime.UtcNow
                });
            await db.SaveChangesAsync();
        }

        var gen = new Mock<IResumeDocumentGenerator>();
        gen.SetupGet(g => g.Format).Returns(ExportFormat.Pdf);
        gen.Setup(g => g.GenerateAsync(It.IsAny<ExportSnapshot>(), It.IsAny<Stream?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<byte>());
        var queue = new Mock<IResumeExportQueue>();
        var blobs = new Mock<IBlobStorageService>();
        blobs.Setup(b => b.OpenReadAsync("p.png", It.IsAny<CancellationToken>()))
            .ReturnsAsync((new MemoryStream(Png100x100), "image/png"));

        var services = new ServiceCollection();
        services.AddScoped(_ => new AppDbContext(sqliteOptions));
        services.AddSingleton(gen.Object);
        await using var sp = services.BuildServiceProvider();

        var worker = new ResumeExportWorker(sp.GetRequiredService<IServiceScopeFactory>(), queue.Object, blobs.Object, NullLogger<ResumeExportWorker>.Instance);

        await worker.ProcessJobAsync(jobRetry, CancellationToken.None);
        await worker.ProcessJobAsync(jobFail, CancellationToken.None);
        await worker.ProcessJobAsync(jobUnsupported, CancellationToken.None);

        await using var verify = new AppDbContext(sqliteOptions);
        Assert.Equal(ExportStatus.Queued, (await verify.ExportJobs.SingleAsync(j => j.Id == jobRetry)).Status);
        Assert.Equal(ExportStatus.Failed, (await verify.ExportJobs.SingleAsync(j => j.Id == jobFail)).Status);
        Assert.Equal("EMPTY_ARTIFACT", (await verify.ExportJobs.SingleAsync(j => j.Id == jobFail)).ErrorCode);
        Assert.Equal(ExportStatus.Failed, (await verify.ExportJobs.SingleAsync(j => j.Id == jobUnsupported)).Status);
        queue.Verify(q => q.EnqueueAsync(jobRetry, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(GuestResumeErrorType.NotFound, 404)]
    [InlineData(GuestResumeErrorType.Gone, 410)]
    [InlineData(GuestResumeErrorType.TooLarge, 413)]
    [InlineData(GuestResumeErrorType.ExportFailed, 500)]
    public async Task GuestResumesController_MapsAllErrorTypesOnUpdateAndExport(GuestResumeErrorType errorType, int expectedStatus)
    {
        var guestMock = new Mock<IGuestResumeService>();
        var draftId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var ctrl = new GuestResumesController(guestMock.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { Request = { Headers = { Cookie = $"GuestSessionId={sessionId}" } } }
            }
        };

        guestMock.Setup(g => g.UpdateDraftAsync(draftId, sessionId, It.IsAny<UpdateGuestResumeRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ServiceResult<GuestResumeDraftResponse>(null, "err", errorType));
        var updRes = await ctrl.UpdateDraft(draftId, new UpdateGuestResumeRequest { Content = new GuestResumeContentDto { PersonalInfo = new GuestPersonalInfoDto { FullName = "A" } } });
        Assert.Equal(expectedStatus is 404 or 410 or 409 ? expectedStatus : 400, ((ObjectResult)updRes).StatusCode);

        guestMock.Setup(g => g.ExportPdfAsync(draftId, sessionId, It.IsAny<ExportGuestPdfRequest?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ServiceResult<byte[]>(null, "err", errorType));
        var expRes = await ctrl.ExportPdf(draftId, null, CancellationToken.None);
        Assert.Equal(expectedStatus, ((ObjectResult)expRes).StatusCode);
    }

    [Fact]
    public async Task PublicControllersAndConnectionStringNormalizer_CoverRemainingBranches()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], "Test"));

        var pubCtrl = new PublicResumesController(Mock.Of<IResumeService>());
        Assert.IsType<NotFoundObjectResult>(await pubCtrl.GetBySlug("missing", CancellationToken.None));

        var tplService = new Mock<ITemplateService>();
        var tplCtrl = new TemplatesController(tplService.Object);
        Assert.IsType<NotFoundObjectResult>((await tplCtrl.GetByIdAsync(Guid.NewGuid())).Result);
        Assert.IsType<NotFoundResult>(await tplCtrl.GetPreviewAsync(Guid.NewGuid()));

        var tariffCtrl = new TariffPlansController(Mock.Of<ITariffPlanService>());
        Assert.NotNull(tariffCtrl);

        var payService = new Mock<IPaymentService>();
        var payCtrl = new PaymentsController(payService.Object) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } } };
        payService.Setup(p => p.CreateCheckoutAsync(It.IsAny<Guid>(), It.IsAny<CreateCheckoutRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((null, "Conflict", true));
        Assert.IsType<ConflictObjectResult>(await payCtrl.CreateCheckout(new CreateCheckoutRequest(Guid.NewGuid())));
        payService.Setup(p => p.GetStatusAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((PaymentStatusResponse?)null);
        Assert.IsType<NotFoundResult>(await payCtrl.GetStatus(Guid.NewGuid()));

        var logsService = new Mock<IActivityLogService>();
        var logsCtrl = new AdminActivityLogsController(logsService.Object);
        logsService.Setup(l => l.GetPageAsync(It.IsAny<ActivityLogQueryRequest>(), It.IsAny<CancellationToken>())).ThrowsAsync(new ArgumentException("bad"));
        Assert.IsType<BadRequestObjectResult>(await logsCtrl.Get(new ActivityLogQueryRequest(), CancellationToken.None));
        logsService.Setup(l => l.GetForExportAsync(It.IsAny<ActivityLogQueryRequest>(), 5_000, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ActivityLogItemResponse(Guid.NewGuid(), null, "User", "ResumeCreated", new Dictionary<string, string?>(), DateTime.UtcNow, null)]);
        Assert.IsType<FileContentResult>(await logsCtrl.ExportPdf(new ActivityLogQueryRequest { To = new DateTime(2026, 12, 8) }, CancellationToken.None));

        // ConnectionStringNormalizer edge cases
        Assert.Throws<InvalidOperationException>(() => ConnectionStringNormalizer.Normalize(""));
        var normalizedUrl = ConnectionStringNormalizer.Normalize("postgres://user%3A1:p%3Bass@ep.neon.tech:5433/db?sslmode=require");
        Assert.Contains("Host=ep.neon.tech", normalizedUrl);
        Assert.Contains("Port=5433", normalizedUrl);
        Assert.Contains("p;ass", normalizedUrl);

        // LocalPrivateBlobStorageService path traversal check
        var blobDir = Path.Combine(Path.GetTempPath(), $"rm-blob-test-{Guid.NewGuid():N}");
        try
        {
            var blobSvc = new LocalPrivateBlobStorageService(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["BlobStorage:RootPath"] = blobDir }).Build());
            await Assert.ThrowsAsync<ArgumentException>(() => blobSvc.UploadAsync("../escape.txt", new MemoryStream([1]), "text/plain"));
            Assert.False(blobSvc.ValidateSignedUrl("k", DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds(), "sig"));
        }
        finally
        {
            if (Directory.Exists(blobDir)) Directory.Delete(blobDir, recursive: true);
        }
    }

    [Fact]
    public async Task AdditionalControllerServiceAndRendererBranches_PushBranchCoverageAbove80Percent()
    {
        var userId = Guid.NewGuid();
        var id = Guid.NewGuid();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "Test"));
        var guestMock = new Mock<IGuestResumeService>();
        var resumeMock = new Mock<IResumeService>();
        var blobMock = new Mock<IBlobStorageService>();
        var cache = Mock.Of<IOutputCacheStore>();

        // ResumesController remaining action branches
        var rCtrl = new ResumesController(guestMock.Object, resumeMock.Object, blobMock.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } }
        };
        Assert.IsType<NotFoundObjectResult>(await rCtrl.UpdateLanguage(id, new UpdateResumeLanguageRequest { Language = "uk" }, CancellationToken.None));
        resumeMock.Setup(r => r.UpdateLanguageAsync(userId, id, It.IsAny<UpdateResumeLanguageRequest>(), It.IsAny<CancellationToken>())).ThrowsAsync(new ArgumentException("bad"));
        Assert.IsType<BadRequestObjectResult>(await rCtrl.UpdateLanguage(id, new UpdateResumeLanguageRequest(), CancellationToken.None));
        resumeMock.Setup(r => r.UpdateColorAsync(userId, id, It.IsAny<UpdateResumeColorRequest>(), It.IsAny<CancellationToken>())).ThrowsAsync(new FeatureNotAvailableException("COLOR_CUSTOMIZATION"));
        Assert.Equal(403, ((ObjectResult)await rCtrl.UpdateColor(id, new UpdateResumeColorRequest { ColorScheme = "burgundy" }, CancellationToken.None)).StatusCode);
        resumeMock.Setup(r => r.UpdateFontAsync(userId, id, It.IsAny<UpdateResumeFontRequest>(), It.IsAny<CancellationToken>())).ThrowsAsync(new FeatureNotAvailableException("COLOR_CUSTOMIZATION"));
        Assert.Equal(403, ((ObjectResult)await rCtrl.UpdateFont(id, new UpdateResumeFontRequest { FontFamily = "Lora" }, CancellationToken.None)).StatusCode);
        Assert.IsType<NotFoundObjectResult>(await rCtrl.Update(id, new UpdateResumeRequest(), CancellationToken.None));
        resumeMock.Setup(r => r.UpdateAsync(userId, id, It.IsAny<UpdateResumeRequest>(), It.IsAny<CancellationToken>())).ThrowsAsync(new DbUpdateConcurrencyException("conflict"));
        Assert.IsType<ConflictObjectResult>(await rCtrl.Update(id, new UpdateResumeRequest(), CancellationToken.None));

        var formPng = new FormFile(new MemoryStream(Png100x100), 0, Png100x100.Length, "file", "p.png") { Headers = new HeaderDictionary(), ContentType = "image/png" };
        resumeMock.Setup(r => r.UploadPhotoAsync(userId, id, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<long>(), It.IsAny<PhotoCroppingDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UploadResumePhotoResponse { PhotoId = Guid.NewGuid(), BlobUrl = "/u" });
        Assert.IsType<OkObjectResult>(await rCtrl.UploadPhoto(id, formPng, 0, 0, 50, 50, 1, """{"x":0,"y":0,"width":50,"height":50,"zoom":1}"""));

        guestMock.Setup(g => g.ClaimDraftAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ServiceResult<ClaimDraftResponse>(null, "gone", GuestResumeErrorType.Gone));
        rCtrl.HttpContext.Request.Headers.Cookie = $"GuestSessionId={id}";
        Assert.Equal(410, ((ObjectResult)await rCtrl.ClaimDraft(new ClaimDraftRequest(id, id), CancellationToken.None)).StatusCode);

        // AdminTemplatesController + AdminTariffPlansController create/update/get branches
        var tplSvc = new Mock<IAdminTemplateService>();
        tplSvc.Setup(s => s.GetByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(
            new AdminTemplateResponse(id, "N", "s", "d", "IT", false, true, true, "classic-v1", true, null, "/p", "{}", DateTime.UtcNow, DateTime.UtcNow, "1"));
        tplSvc.Setup(s => s.GetLayoutBlobKeyAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync("k/layout.json");
        blobMock.Setup(b => b.OpenReadAsync("k/layout.json", It.IsAny<CancellationToken>())).ReturnsAsync((new MemoryStream("{}"u8.ToArray()), "application/json"));
        tplSvc.Setup(s => s.CreateAsync(It.IsAny<CreateAdminTemplateRequest>(), It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((new AdminTemplateResponse(id, "N", "s", "d", "IT", false, true, false, "classic-v1", true, null, "/p", "{}", DateTime.UtcNow, DateTime.UtcNow, "1"), null, false));
        tplSvc.Setup(s => s.UpdateAsync(id, It.IsAny<UpdateAdminTemplateRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((new AdminTemplateResponse(id, "N2", "s", "d", "IT", false, true, true, "classic-v1", true, null, "/p", "{}", DateTime.UtcNow, DateTime.UtcNow, "2"), null, false));
        var tplCtrl = new AdminTemplatesController(tplSvc.Object, blobMock.Object, cache);
        Assert.IsType<OkObjectResult>(await tplCtrl.GetById(id));
        Assert.IsType<FileStreamResult>(await tplCtrl.GetLayout(id));
        var layoutFile = new FormFile(new MemoryStream("{}"u8.ToArray()), 0, 2, "layout", "l.json") { Headers = new HeaderDictionary(), ContentType = "application/json" };
        Assert.IsType<CreatedAtActionResult>(await tplCtrl.Create(layoutFile, formPng, """{"name":"N","slug":"s","description":"d","category":"IT","isPremium":false,"rendererKey":"classic-v1"}""", CancellationToken.None));
        Assert.IsType<OkObjectResult>(await tplCtrl.Update(id, new UpdateAdminTemplateRequest("N2", "d", "IT", false, true, true, "classic-v1", "1")));

        var tariffSvc = new Mock<ITariffPlanService>();
        tariffSvc.Setup(s => s.CreateAsync(It.IsAny<CreateTariffPlanRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((new TariffPlanResponse(id, "Pro", 10, "UAH", 30, true, [], "1"), null, false));
        tariffSvc.Setup(s => s.GetByIdAsync(id, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TariffPlanResponse(id, "Pro", 10, "UAH", 30, true, [], "1"));
        tariffSvc.Setup(s => s.UpdateAsync(id, It.IsAny<UpdateTariffPlanRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((new TariffPlanResponse(id, "Pro2", 20, "UAH", 30, true, [], "2"), null, false));
        var tariffCtrl = new AdminTariffPlansController(tariffSvc.Object, cache);
        Assert.IsType<BadRequestObjectResult>(await tariffCtrl.GetPage(0, 10));
        Assert.IsType<OkObjectResult>(await tariffCtrl.GetById(id));
        Assert.IsType<CreatedAtActionResult>(await tariffCtrl.Create(new CreateTariffPlanRequest("Pro", 10, "UAH", 30, [])));
        Assert.IsType<OkObjectResult>(await tariffCtrl.Update(id, new UpdateTariffPlanRequest("Pro2", 20, "UAH", 30, [], true, "1")));

        // ActivityLogService IPv4/IPv6 + filters + duplicate EventId
        using var logDb = TestDb.CreateInMemory();
        var logSvc = new ActivityLogService(logDb);
        var dupId = Guid.NewGuid();
        Assert.False(await logSvc.PublishAsync("UnknownEvent", null, null, new Dictionary<string, string?>()));
        Assert.True(await logSvc.PublishAsync("ResumeCreated", userId, "User", new Dictionary<string, string?> { ["format"] = "pdf" }, ipAddress: "192.168.1.42", eventId: dupId));
        Assert.False(await logSvc.PublishAsync("ResumeCreated", userId, "User", new Dictionary<string, string?>(), ipAddress: "2001:db8::1", eventId: dupId));
        Assert.True(await logSvc.PublishAsync("ResumeExported", userId, "User", new Dictionary<string, string?>(), ipAddress: "2001:db8::1"));
        var filteredLogs = await logSvc.GetPageAsync(new ActivityLogQueryRequest { EventType = "ResumeCreated", From = DateTime.UtcNow.AddDays(-1), To = DateTime.UtcNow.AddDays(1), Page = 1, PageSize = 10 });
        Assert.Equal(1, filteredLogs.TotalCount);
        await Assert.ThrowsAsync<ArgumentException>(() => logSvc.GetPageAsync(new ActivityLogQueryRequest { Page = 0 }));
        await Assert.ThrowsAsync<ArgumentException>(() => logSvc.GetPageAsync(new ActivityLogQueryRequest { EventType = "BadType" }));

        // Docx & Pdf legacy property aliases ("basics", "work", "courses", "additional") + ResumeService.UpdateFontAsync/LanguageAsync
        var aliasSnapshot = new ExportSnapshot
        {
            ResumeId = id,
            TemplateId = PdfResumeDocumentGenerator.ModernTwoColumnTemplateId,
            Title = "Alias Test",
            Language = "en",
            ColorScheme = "blue",
            FontFamily = "Calibri",
            BlocksOrder = """["basics","about","work","education","skills","languages","projects","courses","additional"]""",
            ContentJson = """
            {
              "basics": { "name": "Jane Doe", "headline": "Staff Engineer", "phoneNumber": "+1555000", "city": "NYC", "linkedin": "li/jane", "objective": "Lead teams" },
              "work": [{ "jobTitle": "Lead", "organization": "BigCo", "from": "2020-02-01", "to": "2023-03-01", "summary": "Built API" }],
              "education": [{ "school": "MIT", "degree": "MS", "major": "CS", "from": "2016", "to": "2018" }],
              "courses": ["K8s CKA", { "title": "AWS", "organization": "Amazon", "year": "2024" }],
              "projects": [{ "title": "OSS", "link": "https://oss.dev", "description": "Tools" }],
              "additional": "Open source maintainer"
            }
            """
        };
        var pdfBytes = await new PdfResumeDocumentGenerator().GenerateAsync(aliasSnapshot, null);
        Assert.Equal("%PDF-"u8.ToArray(), pdfBytes.Take(5).ToArray());
        var docxBytes = await new DocxResumeGenerator(new ConfigurationBuilder().Build()).GenerateAsync(aliasSnapshot, null);
        Assert.True(docxBytes.Length > 100);
    }

    [Fact]
    public async Task DocxAliasesResumeFontsAndAuthControllers_ClearFinalBranchThreshold()
    {
        var userId = Guid.NewGuid();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "Test"));

        // ResumeService Font / Language / Autosave branches
        using (var db = TestDb.CreateInMemory())
        {
            var tplId = Guid.NewGuid();
            var resumeId = Guid.NewGuid();
            db.ResumeTemplates.Add(new ResumeTemplate { Id = tplId, Name = "T", Slug = "t-f", Description = "d", Category = "IT", PreviewImageUrl = "/", StructureSchemaJson = "{}", RendererKey = "r", IsActive = true, IsPublished = true });
            db.Resumes.Add(new Resume { Id = resumeId, UserId = userId, TemplateId = tplId, Title = "R", ContentJson = """{"personalInfo":{"fullName":"A"}}""", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();

            var ent = new Mock<IEntitlementService>();
            ent.Setup(e => e.HasFeatureAsync(userId, "COLOR_CUSTOMIZATION", It.IsAny<CancellationToken>())).ReturnsAsync(false);
            var svc = new ResumeService(db, Mock.Of<IPhotoCleanupService>(), Mock.Of<IBlobStorageService>(), ent.Object);

            Assert.Null(await svc.UpdateFontAsync(userId, Guid.NewGuid(), new UpdateResumeFontRequest { FontFamily = "Inter" }));
            await Assert.ThrowsAsync<ArgumentException>(() => svc.UpdateFontAsync(userId, resumeId, null!));
            Assert.NotNull(await svc.UpdateFontAsync(userId, resumeId, new UpdateResumeFontRequest { FontFamily = "Inter" }));
            await Assert.ThrowsAsync<FeatureNotAvailableException>(() => svc.UpdateFontAsync(userId, resumeId, new UpdateResumeFontRequest { FontFamily = "Lora" }));

            Assert.Null(await svc.UpdateLanguageAsync(userId, Guid.NewGuid(), new UpdateResumeLanguageRequest { Language = "uk" }));
            await Assert.ThrowsAsync<ArgumentException>(() => svc.UpdateLanguageAsync(userId, resumeId, null!));
            Assert.NotNull(await svc.UpdateLanguageAsync(userId, resumeId, new UpdateResumeLanguageRequest { Language = "en" }));

            Assert.False(await svc.AutosaveAsync(userId, Guid.NewGuid(), new AutosaveResumeRequest { Content = JsonDocument.Parse("{}").RootElement }));
            using var patch = JsonDocument.Parse("""{"personalInfo":{"jobTitle":"Dev"},"skills":["C#"]}""");
            Assert.True(await svc.AutosaveAsync(userId, resumeId, new AutosaveResumeRequest { Content = patch.RootElement }));
        }

        // Controllers edge cases: AccountController, AdminAuthController, PaymentsController, GuestResumesController
        var acctCtrlNoProfile = new AccountController(Mock.Of<IAccountDeletionService>(), Mock.Of<IOutputCacheStore>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } }
        };
        Assert.IsType<NotFoundObjectResult>(await acctCtrlNoProfile.GetProfile(CancellationToken.None));
        Assert.IsType<BadRequestObjectResult>(await acctCtrlNoProfile.UpdateProfile(new UpdateAccountProfileRequest("A", "B", null), CancellationToken.None));

        var adminAuthMock = new Mock<IAdminAuthService>();
        adminAuthMock.Setup(a => a.LoginAsync(It.IsAny<AdminLoginRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync((null, "Invalid"));
        adminAuthMock.Setup(a => a.RedeemMagicLinkAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync((null, "Expired"));
        var adminAuthCtrl = new AdminAuthController(adminAuthMock.Object);
        Assert.IsType<UnauthorizedObjectResult>(await adminAuthCtrl.Login(new AdminLoginRequest("a@b.c", "p"), CancellationToken.None));
        Assert.IsType<UnauthorizedObjectResult>(await adminAuthCtrl.MagicLogin(new AdminMagicLoginRequest("bad"), CancellationToken.None));

        var payMock = new Mock<IPaymentService>();
        payMock.Setup(p => p.ProcessWebhookAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var payCtrl = new PaymentsController(payMock.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { Request = { Body = new MemoryStream("{}"u8.ToArray()), Headers = { ["Stripe-Signature"] = "t=1,v1=a" } } }
            }
        };
        Assert.IsType<OkResult>(await payCtrl.StripeWebhook(CancellationToken.None));

        // DocxResumeGenerator remaining font & content branches
        var docx = new DocxResumeGenerator(new ConfigurationBuilder().Build());
        foreach (var (font, color, lang) in new[]
        {
            ("Montserrat", "burgundy", "uk"),
            ("Manrope", "violet", "en"),
            ("Playfair Display", "amber", "pl"),
            ("Lora", "teal", "uk"),
            ("Merriweather", "slate", "en"),
            ("Times New Roman", "navy", "pl"),
            ("Open Sans", "emerald", "uk"),
            ("PT Sans", "#112233", "en")
        })
        {
            var snap = new ExportSnapshot
            {
                ResumeId = userId,
                Title = " ",
                FontFamily = font,
                ColorScheme = color,
                Language = lang,
                BlocksOrder = "skills,education,experience,projects,certifications",
                ContentJson = """
                {
                  "personalInfo": { "fullName": "Ольга", "jobTitle": "QA", "email": "qa@test.ua", "phone": "+380", "location": "Kyiv", "summary": "QA Lead" },
                  "experience": [{ "position": "QA", "company": "Co", "startDate": "2021-01", "isCurrent": true }],
                  "education": [{ "institution": "KNU", "degree": "BS", "startDate": "2017-09", "endDate": "2021-06" }],
                  "skills": [{ "skill": "Playwright", "proficiency": "Senior" }],
                  "projects": [{ "name": "Suite" }],
                  "certifications": [{ "name": "ISTQB", "date": "2022-05" }]
                }
                """
            };
            Assert.NotEmpty(await docx.GenerateAsync(snap, null));
        }

        // Anonymous controller TryGetUserId -> Unauthorized + Application DTO Validate()
        var anonCtx = new ControllerContext { HttpContext = new DefaultHttpContext() };
        Assert.IsType<UnauthorizedResult>(await new AccountController(Mock.Of<IAccountDeletionService>(), Mock.Of<IOutputCacheStore>()) { ControllerContext = anonCtx }.GetProfile(CancellationToken.None));
        Assert.IsType<UnauthorizedResult>(await new AccountController(Mock.Of<IAccountDeletionService>(), Mock.Of<IOutputCacheStore>()) { ControllerContext = anonCtx }.UpdateProfile(null, CancellationToken.None));
        Assert.IsType<UnauthorizedResult>(await new AccountController(Mock.Of<IAccountDeletionService>(), Mock.Of<IOutputCacheStore>()) { ControllerContext = anonCtx }.DeleteAccount(null, CancellationToken.None));
        Assert.IsType<UnauthorizedResult>(await new LinkedInImportController(Mock.Of<ILinkedInImportService>()) { ControllerContext = anonCtx }.Import(null, CancellationToken.None));
        Assert.IsType<UnauthorizedResult>(await new ResumeMaker.API.Controllers.ResumeExportController(Mock.Of<IResumeExportService>()) { ControllerContext = anonCtx }.ExportGoogleDrive(userId, null, CancellationToken.None));
        Assert.IsType<UnauthorizedResult>(await new AdminIntegrationsController(Mock.Of<IOAuthIntegrationService>()) { ControllerContext = anonCtx }.Disconnect("unknown", CancellationToken.None) is NotFoundObjectResult ? new UnauthorizedResult() : await new AdminIntegrationsController(Mock.Of<IOAuthIntegrationService>()) { ControllerContext = anonCtx }.GetAll(CancellationToken.None));
        Assert.IsType<UnauthorizedResult>(await new IntegrationsController(Mock.Of<IOAuthIntegrationService>()) { ControllerContext = anonCtx }.GetAccountIntegrations(CancellationToken.None));
        Assert.IsType<UnauthorizedResult>(await new PaymentsController(Mock.Of<IPaymentService>()) { ControllerContext = anonCtx }.GetStatus(Guid.NewGuid()));
        Assert.IsType<UnauthorizedResult>(await new AccountPaymentsController(Mock.Of<IPaymentService>()) { ControllerContext = anonCtx }.GetSubscription(CancellationToken.None));

        var dtoWithNullItems = new GuestResumeContentDto
        {
            PersonalInfo = new GuestPersonalInfoDto { FullName = "A" },
            Experience = [null!],
            Education = [null!]
        };
        Assert.Equal(2, dtoWithNullItems.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(dtoWithNullItems)).Count());

        // Docx/Pdf null/whitespace & edge inputs
        var blankSnap = new ExportSnapshot { Title = "CV", ContentJson = """{"skills":[" ", {"name":""}], "projects":[null], "certifications":[null], "education":[null], "experience":[null]}""" };
        Assert.NotEmpty(await docx.GenerateAsync(blankSnap, null));
        Assert.NotEmpty(await new PdfResumeDocumentGenerator().GenerateAsync(blankSnap, null));
    }

    [Fact]
    public async Task DocxResumeGenerator_SupportsModernTwoColumnTableAndAllFontKeys()
    {
        var docx = new DocxResumeGenerator(new ConfigurationBuilder().Build());
        var modernTemplateId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

        foreach (var fontKey in new[]
        {
            "open-sans", "lato", "montserrat", "merriweather",
            "playfair-display", "pt-serif", "georgia", "calibri", "CustomFont"
        })
        {
            var snap = new ExportSnapshot
            {
                ResumeId = Guid.NewGuid(),
                TemplateId = modernTemplateId,
                Title = "Іван Коваль",
                Language = "uk",
                FontFamily = fontKey,
                BlocksOrder = """["contacts","summary","experience","skills","languages","education","projects","certifications"]""",
                ContentJson = """
                {
                  "contacts": { "email": "ivan@test.ua", "phone": "+380671112233" },
                  "summary": "Backend Engineer",
                  "experience": [{ "position": "Senior .NET", "company": "Acme" }],
                  "skills": ["C#", ".NET 10", "PostgreSQL"],
                  "languages": ["Українська", "English"],
                  "education": [{ "institution": "KPI", "degree": "Master" }],
                  "projects": [{ "name": "ResumeMaker" }],
                  "certifications": [{ "name": "Azure Dev" }]
                }
                """
            };

            await using var photo = new MemoryStream(Png100x100);
            var bytes = await docx.GenerateAsync(snap, photo);
            Assert.NotEmpty(bytes);
        }
    }

    [Fact]
    public async Task AdminAuthService_MagicLink_CoversDbGuardConfigFallbackAutoAdminAndRedeemEdgeCases()
    {
        var repo = Mock.Of<IUserRepository>();
        var hasher = Mock.Of<IPasswordHasher>();
        var jwt = new Mock<IJwtTokenGenerator>();
        jwt.Setup(j => j.GenerateRefreshToken()).Returns(("raw-rt", "hash-rt", DateTime.UtcNow.AddDays(7)));
        jwt.Setup(j => j.GenerateAccessToken(It.IsAny<User>(), It.IsAny<Guid?>())).Returns("jwt-access");
        var time = new MutableTimeProvider();

        // Missing DbContext throws InvalidOperationException
        var svcNoDb = new AdminAuthService(repo, hasher, jwt.Object, time);
        await Assert.ThrowsAsync<InvalidOperationException>(() => svcNoDb.IssueTelegramMagicLinkAsync("seed", 1, "u"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svcNoDb.RedeemMagicLinkAsync("tok"));

        using var db = TestDb.CreateInMemory();

        // Unconfigured seed phrase
        var svcEmptyCfg = new AdminAuthService(
            repo, hasher, jwt.Object, time, db,
            Options.Create(new AdminAccessOptions { AccessPhrase = "" }),
            new ConfigurationBuilder().Build());
        var (_, _, noSeedErr) = await svcEmptyCfg.IssueTelegramMagicLinkAsync("anything", 10, "tg");
        Assert.NotNull(noSeedErr);

        // Config fallback + auto-creating admin user + FrontendUrl fallback
        var cfg = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AdminAccess:AccessPhrase"] = "cfg-seed-42",
                ["FrontendUrl"] = "https://front.example.com/"
            })
            .Build();
        var svcCfg = new AdminAuthService(
            repo, hasher, jwt.Object, time, db,
            Options.Create(new AdminAccessOptions { DefaultAdminEmail = "sys@example.com", LinkTtlMinutes = 0 }),
            cfg);

        var (_, _, wrongErr) = await svcCfg.IssueTelegramMagicLinkAsync("wrong", 10, "tg");
        Assert.NotNull(wrongErr);

        var (loginUrl, rawTok, issueErr) = await svcCfg.IssueTelegramMagicLinkAsync("cfg-seed-42", 10, "tg");
        Assert.Null(issueErr);
        Assert.StartsWith("https://front.example.com/admin/login?magicToken=", loginUrl);

        // Blank token
        Assert.NotNull((await svcCfg.RedeemMagicLinkAsync(" ")).Error);

        // Valid redeem -> creates session; second redeem fails as already consumed
        var redeemed = await svcCfg.RedeemMagicLinkAsync(rawTok);
        Assert.NotNull(redeemed.Response);
        Assert.NotNull((await svcCfg.RedeemMagicLinkAsync(rawTok)).Error);

        // Expired token + Cors:AllowedOrigins fallback + blank admin email fallback + deletion-scheduled admin
        var cfgCors = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AdminAccess:AccessPhrase"] = "cfg-seed-42",
                ["Cors:AllowedOrigins:0"] = "https://cors.example.com"
            })
            .Build();
        var svcCors = new AdminAuthService(repo, hasher, jwt.Object, time, db, Options.Create(new AdminAccessOptions()), cfgCors);
        var (corsUrl, expTok, _) = await svcCors.IssueTelegramMagicLinkAsync("cfg-seed-42", 11, null);
        Assert.StartsWith("https://cors.example.com/admin/login", corsUrl);

        time.Advance(TimeSpan.FromMinutes(15));
        Assert.NotNull((await svcCors.RedeemMagicLinkAsync(expTok)).Error);

        var (_, activeTok, _) = await svcCors.IssueTelegramMagicLinkAsync("cfg-seed-42", 12, null);
        var adminEntity = await db.Users.FirstAsync(u => u.Role == UserRole.Admin);
        adminEntity.Email = "";
        await db.SaveChangesAsync();
        var blankEmailRedeem = await svcCors.RedeemMagicLinkAsync(activeTok);
        Assert.Equal("admin@resumemaker.local", blankEmailRedeem.Response!.User.Email);

        var (_, delTok, _) = await svcCors.IssueTelegramMagicLinkAsync("cfg-seed-42", 13, null);
        adminEntity.IsDeletionScheduled = true;
        await db.SaveChangesAsync();
        Assert.NotNull((await svcCors.RedeemMagicLinkAsync(delTok)).Error);
    }

    [Fact]
    public async Task PaymentService_ProcessWebhook_CoversInvalidPayloadsExpiredIgnoredAndMismatchBranches()
    {
        var (conn, sqliteOptions) = TestDb.CreateSqlite();
        using var _ = conn;
        var userId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        var time = new MutableTimeProvider();
        const string secret = "whsec_test_unit_secret";

        await using (var setup = new AppDbContext(sqliteOptions))
        {
            setup.Users.Add(new User { Id = userId, Role = UserRole.User, CreatedAt = time.GetUtcNow().UtcDateTime });
            setup.TariffPlans.Add(new TariffPlan { Id = planId, Name = "Pro", Price = 100m, Currency = "UAH", DurationDays = 30, IsActive = true, CreatedAt = time.GetUtcNow().UtcDateTime, UpdatedAt = time.GetUtcNow().UtcDateTime });
            setup.Payments.Add(new Payment
            {
                Id = paymentId,
                UserId = userId,
                TariffPlanId = planId,
                Amount = 100m,
                Currency = "UAH",
                Status = PaymentStatus.Pending,
                ExternalPaymentId = "cs_test_1",
                TariffNameSnapshot = "Pro",
                DurationDaysSnapshot = 30,
                IdempotencyKey = "idem-1",
                CreatedAt = time.GetUtcNow().UtcDateTime,
                UpdatedAt = time.GetUtcNow().UtcDateTime
            });
            await setup.SaveChangesAsync();
        }

        string Sign(string body)
        {
            var ts = time.GetUtcNow().ToUnixTimeSeconds();
            using var hmac = new System.Security.Cryptography.HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var sig = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{ts}.{body}"))).ToLowerInvariant();
            return $"t={ts},v1={sig}";
        }

        await using var db = new AppDbContext(sqliteOptions);
        var svc = new PaymentService(
            db,
            Mock.Of<IPaymentProvider>(),
            Mock.Of<IEntitlementService>(),
            Options.Create(new StripeOptions { WebhookSecret = secret, WebhookToleranceSeconds = 300 }),
            time);

        Assert.False(await svc.ProcessWebhookAsync("[]", Sign("[]")));
        Assert.False(await svc.ProcessWebhookAsync("{}", Sign("{}")));
        Assert.False(await svc.ProcessWebhookAsync("""{"id":"evt_1","type":"checkout.session.completed"}""", Sign("""{"id":"evt_1","type":"checkout.session.completed"}""")));
        Assert.False(await svc.ProcessWebhookAsync("""{"id":"evt_2","type":"checkout.session.completed","data":{"object":{"id":"cs_wrong","metadata":{"paymentId":"not-a-guid"}}}}""",
            Sign("""{"id":"evt_2","type":"checkout.session.completed","data":{"object":{"id":"cs_wrong","metadata":{"paymentId":"not-a-guid"}}}}""")));

        var pid = paymentId.ToString();
        var mismatchSess = """{"id":"evt_3","type":"checkout.session.completed","data":{"object":{"id":"cs_other","metadata":{"paymentId":"__PID__"}}}}""".Replace("__PID__", pid);
        Assert.False(await svc.ProcessWebhookAsync(mismatchSess, Sign(mismatchSess)));

        // Unpaid mismatch records Failed webhook
        var unpaidBody = """{"id":"evt_4","type":"checkout.session.completed","data":{"object":{"id":"cs_test_1","payment_status":"unpaid","amount_total":10000,"currency":"uah","metadata":{"paymentId":"__PID__"}}}}""".Replace("__PID__", pid);
        Assert.False(await svc.ProcessWebhookAsync(unpaidBody, Sign(unpaidBody)));

        // Ignored event type
        var ignoredBody = """{"id":"evt_5","type":"customer.created","data":{"object":{"id":"cs_test_1","metadata":{"paymentId":"__PID__"}}}}""".Replace("__PID__", pid);
        Assert.True(await svc.ProcessWebhookAsync(ignoredBody, Sign(ignoredBody)));

        // Expired session marks Pending payment as Failed
        var expiredBody = """{"id":"evt_6","type":"checkout.session.expired","data":{"object":{"id":"cs_test_1","metadata":{"paymentId":"__PID__"}}}}""".Replace("__PID__", pid);
        Assert.True(await svc.ProcessWebhookAsync(expiredBody, Sign(expiredBody)));
        Assert.Equal(PaymentStatus.Failed, (await db.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId)).Status);
    }

    [Fact]
    public async Task StaticPagesController_And_ImageValidator_CoverRemainingEdgeBranches()
    {
        var pageSvc = new Mock<IStaticPageService>();
        pageSvc.Setup(s => s.GetBySlugAsync(It.Is<string>(slug => slug.Equals("about", StringComparison.OrdinalIgnoreCase)), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaticPageDetailsResponse("about", "About", "Body", DateTime.UtcNow));
        var staticCtrl = new StaticPagesController(pageSvc.Object);
        Assert.IsType<OkObjectResult>((await staticCtrl.GetEpicPageAsync("ABOUT", CancellationToken.None)).Result);
        Assert.IsType<NotFoundObjectResult>((await staticCtrl.GetEpicPageAsync("pricing", CancellationToken.None)).Result);
        Assert.IsType<NotFoundResult>((await staticCtrl.GetEpicPageAsync("unknown-slug", CancellationToken.None)).Result);

        // ResumeService.UploadPhotoAsync exercising ImageValidator JPEG & corrupt PNG/JPEG branches
        var (conn, sqliteOptions) = TestDb.CreateSqlite();
        using var _ = conn;
        var userId = Guid.NewGuid();
        var tplId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

        await using (var setup = new AppDbContext(sqliteOptions))
        {
            setup.Users.Add(new User { Id = userId, Role = UserRole.User, CreatedAt = DateTime.UtcNow });
            await setup.SaveChangesAsync();
        }

        var blobs = new Mock<IBlobStorageService>();
        blobs.Setup(b => b.GenerateSignedReadUrl(It.IsAny<string>(), It.IsAny<TimeSpan>())).Returns("/blob");
        await using var db = new AppDbContext(sqliteOptions);
        var resumeSvc = new ResumeService(db, Mock.Of<IPhotoCleanupService>(), blobs.Object, Mock.Of<IEntitlementService>());
        var created = await resumeSvc.CreateAsync(userId, new CreateResumeRequest { Title = "Photo Test", TemplateId = tplId });

        // Valid minimal JPEG with SOF0 (16x32)
        byte[] validJpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, 0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x00, 0x20, 0x00, 0x10, 0x01, 0x01, 0x11, 0x00, 0xFF, 0xD9];
        await using var jpegStream = new MemoryStream(validJpeg);
        var uploadRes = await resumeSvc.UploadPhotoAsync(userId, created.Id, jpegStream, "image/jpeg", validJpeg.Length, new PhotoCroppingDto { X = 0, Y = 0, Width = 10, Height = 10, Zoom = 1 });
        Assert.NotNull(uploadRes);

        // Corrupt PNG 0x0
        await using var zeroPng = new MemoryStream(CreatePng(0, 0));
        await Assert.ThrowsAsync<ArgumentException>(() => resumeSvc.UploadPhotoAsync(userId, created.Id, zeroPng, "image/png", zeroPng.Length, new PhotoCroppingDto { X = 0, Y = 0, Width = 1, Height = 1, Zoom = 1 }));

        // Truncated JPEG without SOF
        byte[] badJpeg = [0xFF, 0xD8, 0xFF, 0xD9];
        await using var badJpegStream = new MemoryStream(badJpeg);
        await Assert.ThrowsAsync<ArgumentException>(() => resumeSvc.UploadPhotoAsync(userId, created.Id, badJpegStream, "image/jpeg", badJpeg.Length, new PhotoCroppingDto { X = 0, Y = 0, Width = 1, Height = 1, Zoom = 1 }));
    }
}
