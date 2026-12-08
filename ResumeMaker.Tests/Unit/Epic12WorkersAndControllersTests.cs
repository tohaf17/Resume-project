using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Resume_Maker.Controllers;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.BackgroundServices;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Services;
using ResumeMaker.Tests.Support;
using Xunit;

namespace ResumeMaker.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class Epic12WorkersAndControllersTests
{
    [Fact]
    public async Task StaticPagesTemplatesAndAnalytics_ServicesAndControllersWorkEndToEnd()
    {
        using var db = TestDb.CreateInMemory();
        var blobMock = new Mock<IBlobStorageService>();
        blobMock.Setup(b => b.OpenReadAsync("templates/p/preview.png", It.IsAny<CancellationToken>()))
            .ReturnsAsync((new MemoryStream([1, 2, 3]), "image/png"));

        db.StaticPages.AddRange(
            new StaticPage { Id = Guid.NewGuid(), Slug = "about", Title = "About", Content = "<script>alert(1)</script>", IsPublished = true, UpdatedAt = DateTime.UtcNow },
            new StaticPage { Id = Guid.NewGuid(), Slug = "hidden", Title = "Hidden", Content = "Secret", IsPublished = false, UpdatedAt = DateTime.UtcNow });
        var tplId = Guid.NewGuid();
        db.ResumeTemplates.AddRange(
            new ResumeTemplate { Id = tplId, Name = "Classic", Slug = "classic-s", Description = "d", Category = "IT", PreviewImageUrl = "/img.png", PreviewBlobKey = "templates/p/preview.png", StructureSchemaJson = "{}", RendererKey = "r", IsActive = true, IsPublished = true, IsPremium = false },
            new ResumeTemplate { Id = Guid.NewGuid(), Name = "Draft", Slug = "draft-s", Description = "d", Category = "Design", PreviewImageUrl = "/d.png", PreviewBlobKey = "", StructureSchemaJson = "{}", RendererKey = "r", IsActive = false, IsPublished = false });
        await db.SaveChangesAsync();

        var pageService = new StaticPageService(db);
        var pagesCtrl = new StaticPagesController(pageService);
        var published = await pageService.GetAllPublishedAsync();
        Assert.Single(published);
        Assert.IsType<OkObjectResult>((await pagesCtrl.GetAllAsync()).Result);
        var aboutResult = await pagesCtrl.GetBySlugAsync("ABOUT", CancellationToken.None);
        var aboutOk = Assert.IsType<OkObjectResult>(aboutResult.Result);
        Assert.DoesNotContain("<script>", ((StaticPageDetailsResponse)aboutOk.Value!).Content);
        Assert.IsType<NotFoundObjectResult>((await pagesCtrl.GetBySlugAsync("hidden", CancellationToken.None)).Result);
        Assert.IsType<NotFoundObjectResult>((await pagesCtrl.GetBySlugAsync("   ", CancellationToken.None)).Result);
        Assert.IsType<NotFoundResult>((await pagesCtrl.GetEpicPageAsync("unknown", CancellationToken.None)).Result);

        var tplService = new TemplateService(db, blobMock.Object);
        Assert.Single(await tplService.GetGalleryAsync("IT", false));
        Assert.NotNull(await tplService.GetByIdAsync(tplId));
        Assert.Null(await tplService.GetByIdAsync(Guid.NewGuid()));
        Assert.NotNull(await tplService.GetPreviewAsync(tplId));
        Assert.Null(await tplService.GetPreviewAsync(Guid.NewGuid()));

        var analytics = new RegistrationPromptAnalyticsService(db, new ActivityLogService(db));
        var sessionId = Guid.NewGuid();
        var analyticsCtrl = new RegistrationPromptAnalyticsController(analytics)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    Request = { Headers = { Cookie = $"GuestSessionId={sessionId}" } }
                }
            }
        };

        Assert.IsType<BadRequestObjectResult>((await analyticsCtrl.TrackAsync(new TrackRegistrationPromptRequest((RegistrationPromptEventType)999, "editor"), CancellationToken.None)).Result);
        Assert.IsType<BadRequestObjectResult>((await analyticsCtrl.TrackAsync(new TrackRegistrationPromptRequest(RegistrationPromptEventType.Shown, "  "), CancellationToken.None)).Result);
        Assert.IsType<ObjectResult>((await analyticsCtrl.TrackAsync(new TrackRegistrationPromptRequest(RegistrationPromptEventType.Shown, "editor", "classic-s", "s-1"), CancellationToken.None)).Result);

        Assert.IsType<BadRequestObjectResult>((await analyticsCtrl.TrackEventAsync(new RegistrationPromptShownRequest("OtherEvent", "5min_active", sessionId), CancellationToken.None)).Result);
        var createdEvent = Assert.IsType<ObjectResult>((await analyticsCtrl.TrackEventAsync(new RegistrationPromptShownRequest("RegistrationPromptShown", "5min_active", sessionId), CancellationToken.None)).Result);
        Assert.Equal(201, createdEvent.StatusCode);
        Assert.Equal(2, await db.ActivityLogs.CountAsync());
    }

    [Fact]
    public async Task BackgroundWorkers_AccountDeletionSubscriptionExpirationAndTemplateCleanup_ProcessPendingWork()
    {
        var connStr = $"Data Source=bgworkers_{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        using var keepAliveConn = new Microsoft.Data.Sqlite.SqliteConnection(connStr);
        keepAliveConn.Open();
        var sqliteOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connStr).Options;
        using (var initDb = new AppDbContext(sqliteOptions))
        {
            initDb.Database.EnsureCreated();
        }
        var userId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var resumeId = Guid.NewGuid();
        var photoId = Guid.NewGuid();
        var tplId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();

        await using (var db = new AppDbContext(sqliteOptions))
        {
            db.Users.Add(new User { Id = userId, TelegramUserId = 888999L, TariffPlanId = planId, Role = UserRole.User, CreatedAt = DateTime.UtcNow, IsDeletionScheduled = true });
            db.TariffPlans.Add(new TariffPlan { Id = planId, Name = "ProTest", Price = 199, Currency = "UAH", DurationDays = 30, IsActive = true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            db.Subscriptions.Add(new Subscription { Id = subId, UserId = userId, TariffPlanId = planId, Status = SubscriptionStatus.Active, StartedAt = DateTime.UtcNow.AddDays(-35), ExpiresAt = DateTime.UtcNow.AddDays(-1) });
            db.ResumeTemplates.Add(new ResumeTemplate { Id = tplId, Name = "T", Slug = "t-bg", Description = "d", Category = "c", PreviewImageUrl = "/", StructureSchemaJson = "{}", RendererKey = "r", IsActive = true, IsPublished = true });
            db.Resumes.Add(new Resume { Id = resumeId, UserId = userId, TemplateId = tplId, Title = "R", CurrentPhotoId = photoId, ContentJson = "{}", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            db.ResumePhotos.Add(new ResumePhoto { Id = photoId, ResumeId = resumeId, BlobKey = "k/p.png", ContentType = "image/png", IsCurrent = true, CreatedAt = DateTime.UtcNow });
            db.ResumeVersions.Add(new ResumeVersion { Id = Guid.NewGuid(), ResumeId = resumeId, TemplateId = tplId, VersionNumber = 1, Title = "R", PhotoId = photoId, ContentJson = "{}", CreatedAt = DateTime.UtcNow });
            db.ExportJobs.Add(new ExportJob { Id = Guid.NewGuid(), ResumeId = resumeId, UserId = userId, Format = ExportFormat.Pdf, Status = ExportStatus.Completed, FileKey = "k/e.pdf", CreatedAt = DateTime.UtcNow });
            db.Payments.Add(new Payment { Id = paymentId, UserId = userId, TariffPlanId = planId, SubscriptionId = subId, Amount = 199, Currency = "UAH", Status = PaymentStatus.Succeeded, TariffNameSnapshot = "Pro", IdempotencyKey = "k", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            db.PaymentWebhookEvents.Add(new PaymentWebhookEvent { Id = Guid.NewGuid(), PaymentId = paymentId, Provider = "Stripe", ExternalEventId = "ev_1", Status = PaymentWebhookStatus.Processed, ReceivedAt = DateTime.UtcNow });
            db.RefreshTokens.Add(new RefreshToken { Id = Guid.NewGuid(), UserId = userId, TokenHash = "h", CreatedAt = DateTime.UtcNow, ExpiresAt = DateTime.UtcNow.AddDays(1) });
            db.IntegrationTokens.Add(new IntegrationToken { Id = Guid.NewGuid(), Provider = IntegrationProvider.LinkedIn, UserId = userId, AccessTokenEncrypted = "e", ExpiresAt = DateTime.UtcNow.AddHours(1), ConnectedAt = DateTime.UtcNow, Status = "Active", SubjectId = "s" });
            db.OAuthStates.Add(new OAuthState { Id = Guid.NewGuid(), StateHash = "sh", ActorId = userId, ActorRole = "User", Provider = IntegrationProvider.LinkedIn, SessionBindingHash = "sb", PkceVerifierEncrypted = "v", RedirectPath = "/editor", CreatedAt = DateTime.UtcNow, ExpiresAt = DateTime.UtcNow.AddMinutes(10) });
            db.TelegramAuthRequests.Add(new TelegramAuthRequest { Id = Guid.NewGuid(), TelegramChatId = 888999L, Status = StatusRequest.Confirmed, CreatedAt = DateTime.UtcNow, ExpiresAt = DateTime.UtcNow.AddMinutes(5) });
            db.AccountDeletionRequests.Add(new AccountDeletionRequest { Id = Guid.NewGuid(), UserId = userId, Status = AccountDeletionStatus.DeletionScheduled, RequestedAt = DateTime.UtcNow, StatusAccessTokenHash = "th", StatusAccessTokenExpiresAt = DateTime.UtcNow.AddMinutes(15) });
            db.TemplateBlobCleanupOutbox.Add(new TemplateBlobCleanupOutboxItem { Id = Guid.NewGuid(), TemplateId = tplId, LayoutBlobKey = "l.json", PreviewBlobKey = "p.png", CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }

        var blobStorage = new Mock<IBlobStorageService>();
        var services = new ServiceCollection();
        services.AddScoped(_ => new AppDbContext(sqliteOptions));
        services.AddSingleton(blobStorage.Object);
        await using var sp = services.BuildServiceProvider();
        var scopeFactory = sp.GetRequiredService<IServiceScopeFactory>();

        static async Task WaitUntilAsync(Func<AppDbContext, Task<bool>> predicate, Microsoft.EntityFrameworkCore.DbContextOptions<AppDbContext> options)
        {
            for (var i = 0; i < 200; i++)
            {
                try
                {
                    await using var checkDb = new AppDbContext(options);
                    if (await predicate(checkDb))
                        return;
                }
                catch (Microsoft.Data.Sqlite.SqliteException)
                {
                    // Ігноруємо тимчасове блокування SQLite, поки воркер виконує транзакцію запису.
                }

                await Task.Delay(25);
            }

            throw new TimeoutException("Фоновий воркер не встиг завершити роботу протягом 5 секунд.");
        }

        // 1. Run SubscriptionExpirationBackgroundService until subscription expires
        var subWorker = new SubscriptionExpirationBackgroundService(scopeFactory, NullLogger<SubscriptionExpirationBackgroundService>.Instance);
        await subWorker.StartAsync(CancellationToken.None);
        try
        {
            await WaitUntilAsync(
                db => db.Subscriptions.AnyAsync(s => s.Id == subId && s.Status == SubscriptionStatus.Expired),
                sqliteOptions);
        }
        finally
        {
            await subWorker.StopAsync(CancellationToken.None);
        }

        await using (var checkSub = new AppDbContext(sqliteOptions))
        {
            Assert.Equal(SubscriptionStatus.Expired, (await checkSub.Subscriptions.SingleAsync(s => s.Id == subId)).Status);
            Assert.Null((await checkSub.Users.SingleAsync(u => u.Id == userId)).TariffPlanId);
        }

        // 2. Run TemplateBlobCleanupBackgroundService until outbox item is processed
        var tplWorker = new TemplateBlobCleanupBackgroundService(scopeFactory, NullLogger<TemplateBlobCleanupBackgroundService>.Instance);
        await tplWorker.StartAsync(CancellationToken.None);
        try
        {
            await WaitUntilAsync(
                db => db.TemplateBlobCleanupOutbox.AnyAsync(item => item.TemplateId == tplId && item.ProcessedAt != null),
                sqliteOptions);
        }
        finally
        {
            await tplWorker.StopAsync(CancellationToken.None);
        }

        blobStorage.Verify(b => b.DeleteAsync("l.json", It.IsAny<CancellationToken>()), Times.Once);
        blobStorage.Verify(b => b.DeleteAsync("p.png", It.IsAny<CancellationToken>()), Times.Once);

        // 3. Run AccountDeletionBackgroundService until deletion completes
        var delWorker = new AccountDeletionBackgroundService(scopeFactory, NullLogger<AccountDeletionBackgroundService>.Instance);
        await delWorker.StartAsync(CancellationToken.None);
        try
        {
            await WaitUntilAsync(
                db => db.AccountDeletionRequests.AnyAsync(r => r.UserId == userId && r.Status == AccountDeletionStatus.Completed),
                sqliteOptions);
        }
        finally
        {
            await delWorker.StopAsync(CancellationToken.None);
        }

        await using var verify = new AppDbContext(sqliteOptions);
        Assert.Equal(AccountDeletionStatus.Completed, (await verify.AccountDeletionRequests.SingleAsync()).Status);
        Assert.Empty(await verify.Users.ToListAsync());
        Assert.Empty(await verify.Resumes.ToListAsync());
        Assert.Empty(await verify.IntegrationTokens.ToListAsync());
        Assert.Empty(await verify.OAuthStates.ToListAsync());
        Assert.Empty(await verify.RefreshTokens.ToListAsync());
        blobStorage.Verify(b => b.DeleteAsync("k/p.png", It.IsAny<CancellationToken>()), Times.Once);
        blobStorage.Verify(b => b.DeleteAsync("k/e.pdf", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AdminTemplatesTariffsAndPaymentsControllers_ReturnExpectedHttpResults()
    {
        var userId = Guid.NewGuid();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "Test"));
        var cache = Mock.Of<IOutputCacheStore>();

        var adminTpl = new Mock<IAdminTemplateService>();
        var tplCtrl = new AdminTemplatesController(adminTpl.Object, Mock.Of<IBlobStorageService>(), cache)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } }
        };
        adminTpl.Setup(s => s.GetPageAsync(1, 20, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(new AdminTemplateListResponse([], 0, 1, 20));
        Assert.IsType<OkObjectResult>(await tplCtrl.GetPage(1, 20, null, null, CancellationToken.None));
        adminTpl.Setup(s => s.DeleteAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((true, false, null));
        Assert.IsType<NoContentResult>(await tplCtrl.Delete(Guid.NewGuid(), CancellationToken.None));
        adminTpl.Setup(s => s.DeleteAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((true, true, "In use"));
        Assert.IsType<ConflictObjectResult>(await tplCtrl.Delete(Guid.NewGuid(), CancellationToken.None));

        var tariff = new Mock<ITariffPlanService>();
        var tariffCtrl = new AdminTariffPlansController(tariff.Object, cache);
        tariff.Setup(s => s.GetPageAsync(1, 20, null, It.IsAny<CancellationToken>())).ReturnsAsync(new TariffPlanListResponse([], 0, 1, 20));
        Assert.IsType<OkObjectResult>(await tariffCtrl.GetPage(1, 20, null, CancellationToken.None));
        tariff.Setup(s => s.DeleteAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((true, false, null));
        Assert.IsType<NoContentResult>(await tariffCtrl.Delete(Guid.NewGuid(), CancellationToken.None));
        tariff.Setup(s => s.DeleteAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((true, true, "TARIFF_IN_USE"));
        Assert.IsType<ConflictObjectResult>(await tariffCtrl.Delete(Guid.NewGuid(), CancellationToken.None));

        var payment = new Mock<IPaymentService>();
        var acctPayCtrl = new AccountPaymentsController(payment.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } }
        };
        Assert.IsType<BadRequestObjectResult>(await acctPayCtrl.GetHistory(0, 10, CancellationToken.None));
        Assert.IsType<OkObjectResult>(await acctPayCtrl.GetHistory(1, 10, CancellationToken.None));
        Assert.IsType<OkObjectResult>(await acctPayCtrl.GetSubscription(CancellationToken.None));
    }
}
