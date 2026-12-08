using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Moq;
using Resume_Maker.Controllers;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Services;
using ResumeMaker.Tests.Support;
using Xunit;

namespace ResumeMaker.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class Epic12BranchCoverageBoostTests
{
    private static readonly byte[] MinimalJpeg =
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01,
        0x00, 0x01, 0x00, 0x00, 0xFF, 0xD9
    ];

    private static readonly byte[] MinimalWebp =
        Encoding.ASCII.GetBytes("RIFF\x12\x00\x00\x00WEBPVP8 \x06\x00\x00\x00\x00\x00\x00\x00\x00\x00");

    private static string BuildStripeCompletedEvent(
        string eventId,
        Guid paymentId,
        long amountTotal,
        string eventType = "checkout.session.completed") =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            id = eventId,
            type = eventType,
            data = new
            {
                @object = new
                {
                    id = $"cs_{eventId}",
                    payment_status = "paid",
                    amount_total = amountTotal,
                    currency = "uah",
                    metadata = new { paymentId = paymentId.ToString() }
                }
            }
        });

    private static string SignStripe(string body, long timestamp, string key)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        var sig = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{body}"))).ToLowerInvariant();
        return $"t={timestamp},v1={sig}";
    }

    [Theory]
    [InlineData("green")]
    [InlineData("purple")]
    [InlineData("red")]
    [InlineData("dark")]
    [InlineData("slate")]
    [InlineData("emerald")]
    [InlineData("navy")]
    [InlineData("amber")]
    [InlineData("custom-unknown")]
    [InlineData(null)]
    public async Task PdfAndDocxGenerators_HandleEmptyContentAllColorAliasesAndBinaryImageFormats(string? color)
    {
        var snapshot = new ExportSnapshot
        {
            ResumeId = Guid.NewGuid(),
            TemplateId = color == "purple"
                ? PdfResumeDocumentGenerator.ModernTwoColumnTemplateId
                : Guid.NewGuid(),
            Title = "",
            ColorScheme = color,
            FontFamily = color == "green" ? null : "Playfair Display",
            Language = color == "dark" ? "en" : color == "red" ? "pl" : "uk",
            BlocksOrder = color == "navy" ? null : """["personalInfo","summary"]""",
            ContentJson = color == "slate"
                ? "{}"
                : """{"personalInfo":{"fullName":"","email":"a@b.c"},"additionalInfo":"Extra note","certifications":["Cert A"]}"""
        };

        var pdfGen = new PdfResumeDocumentGenerator();
        await using var stream = new MemoryStream(color == "green" ? MinimalJpeg : MinimalWebp);
        var pdf = await pdfGen.GenerateAsync(snapshot, color == "dark" ? null : stream);
        Assert.Equal("%PDF-"u8.ToArray(), pdf.Take(5).ToArray());

        var docxGen = new DocxResumeGenerator(new ConfigurationBuilder().Build());
        await using var stream2 = new MemoryStream(color == "red" ? MinimalWebp : MinimalJpeg);
        var docx = await docxGen.GenerateAsync(snapshot, color == "slate" ? null : stream2);
        Assert.True(docx.Length > 100);
    }

    [Fact]
    public async Task PaymentService_CoversCheckoutFailuresWebhookValidationAndSubscriptionRenewal()
    {
        var (conn, sqliteOptions) = TestDb.CreateSqlite();
        using var _ = conn;
        var time = new MutableTimeProvider();
        var userId = Guid.NewGuid();
        var freePlanId = Guid.NewGuid();
        var proPlanId = Guid.NewGuid();
        var oldPlanId = Guid.NewGuid();
        var paymentId1 = Guid.NewGuid();
        var paymentId2 = Guid.NewGuid();
        const string webhookSecret = "dummy-webhook-key-for-branch-tests";

        await using (var db = new Infrastructure.Persistence.AppDbContext(sqliteOptions))
        {
            db.Users.Add(new User { Id = userId, Role = UserRole.User, CreatedAt = time.GetUtcNow().UtcDateTime });
            db.TariffPlans.AddRange(
                new TariffPlan { Id = freePlanId, Name = "FreeTier", Price = 0m, Currency = "UAH", DurationDays = 0, IsActive = true, CreatedAt = time.GetUtcNow().UtcDateTime, UpdatedAt = time.GetUtcNow().UtcDateTime },
                new TariffPlan { Id = oldPlanId, Name = "Starter", Price = 99m, Currency = "UAH", DurationDays = 30, IsActive = true, CreatedAt = time.GetUtcNow().UtcDateTime, UpdatedAt = time.GetUtcNow().UtcDateTime },
                new TariffPlan { Id = proPlanId, Name = "ProBranch", Price = 199m, Currency = "UAH", DurationDays = 30, IsActive = true, CreatedAt = time.GetUtcNow().UtcDateTime, UpdatedAt = time.GetUtcNow().UtcDateTime });
            db.Subscriptions.Add(new Subscription
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                TariffPlanId = oldPlanId,
                Status = SubscriptionStatus.Active,
                StartedAt = time.GetUtcNow().UtcDateTime.AddDays(-5),
                ExpiresAt = time.GetUtcNow().UtcDateTime.AddDays(25)
            });
            db.Payments.AddRange(
                new Payment
                {
                    Id = paymentId1,
                    UserId = userId,
                    TariffPlanId = proPlanId,
                    Amount = 199m,
                    Currency = "UAH",
                    Status = PaymentStatus.Pending,
                    DurationDaysSnapshot = 30,
                    TariffNameSnapshot = "ProBranch",
                    IdempotencyKey = "pay-1",
                    CreatedAt = time.GetUtcNow().UtcDateTime,
                    UpdatedAt = time.GetUtcNow().UtcDateTime
                },
                new Payment
                {
                    Id = paymentId2,
                    UserId = userId,
                    TariffPlanId = proPlanId,
                    Amount = 199m,
                    Currency = "UAH",
                    Status = PaymentStatus.Pending,
                    DurationDaysSnapshot = 30,
                    TariffNameSnapshot = "ProBranch",
                    IdempotencyKey = "pay-2",
                    CreatedAt = time.GetUtcNow().UtcDateTime,
                    UpdatedAt = time.GetUtcNow().UtcDateTime
                });
            await db.SaveChangesAsync();
        }

        await using var ctx = new Infrastructure.Persistence.AppDbContext(sqliteOptions);
        var provider = new Mock<IPaymentProvider>();
        var entitlement = new Mock<IEntitlementService>();
        entitlement.Setup(e => e.GetFeatureCodesAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(new HashSet<string> { "EXPORT_DOCX" });
        var logMock = new Mock<IActivityLogService>();
        logMock.Setup(a => a.PublishAsync(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var service = new PaymentService(ctx, provider.Object, entitlement.Object, Options.Create(new StripeOptions { WebhookSecret = webhookSecret, WebhookToleranceSeconds = 300 }), time, logMock.Object);

        // Checkout negative/edge branches
        Assert.NotNull((await service.CreateCheckoutAsync(userId, new CreateCheckoutRequest(proPlanId), "")).Error);
        Assert.NotNull((await service.CreateCheckoutAsync(userId, new CreateCheckoutRequest(Guid.NewGuid()), "k1")).Error);
        Assert.NotNull((await service.CreateCheckoutAsync(userId, new CreateCheckoutRequest(freePlanId), "k2")).Error);
        Assert.True((await service.CreateCheckoutAsync(userId, new CreateCheckoutRequest(oldPlanId), "pay-1")).Conflict);

        // Webhook edge cases
        var ts = time.GetUtcNow().ToUnixTimeSeconds();
        const string badJson = "not-json";
        Assert.False(await service.ProcessWebhookAsync(badJson, SignStripe(badJson, ts, webhookSecret)));

        var wrongAmountBody = BuildStripeCompletedEvent("evt_amt", paymentId2, 100);
        Assert.False(await service.ProcessWebhookAsync(wrongAmountBody, SignStripe(wrongAmountBody, ts, webhookSecret)));

        var ignoredEvent = BuildStripeCompletedEvent("evt_ign", paymentId2, 19900, "customer.created");
        Assert.True(await service.ProcessWebhookAsync(ignoredEvent, SignStripe(ignoredEvent, ts, webhookSecret)));
        // Duplicate processed event returns true immediately
        Assert.True(await service.ProcessWebhookAsync(ignoredEvent, SignStripe(ignoredEvent, ts, webhookSecret)));

        // Paid webhook cancels other active subscription and activates new plan
        var paid1 = BuildStripeCompletedEvent("evt_paid1", paymentId1, 19900);
        Assert.True(await service.ProcessWebhookAsync(paid1, SignStripe(paid1, ts, webhookSecret)));

        // Second paid webhook extends active subscription on same plan
        var paid2 = BuildStripeCompletedEvent("evt_paid2", paymentId2, 19900);
        Assert.True(await service.ProcessWebhookAsync(paid2, SignStripe(paid2, ts, webhookSecret)));

        var status = await service.GetStatusAsync(userId, paymentId1);
        Assert.Equal("Succeeded", status?.Status);
        var history = await service.GetHistoryAsync(userId, 1, 10);
        Assert.Equal(2, history.TotalCount);
        var sub = await service.GetSubscriptionAsync(userId);
        Assert.Equal("ProBranch", sub.TariffPlan);
    }

    [Fact]
    public async Task TariffPlanService_CoversCreateUpdateDeleteAndPagingFilters()
    {
        var time = new MutableTimeProvider();
        await using var db = TestDb.CreateInMemory();
        db.Features.Add(new Feature
        {
            Id = Guid.Parse("10000000-0000-0000-0000-000000000001"),
            Code = "EXPORT_DOCX",
            Name = "Експорт DOCX"
        });
        await db.SaveChangesAsync();
        var service = new TariffPlanService(db, time);

        // Invalid creation cases
        Assert.NotNull((await service.CreateAsync(new CreateTariffPlanRequest("", 10, "UAH", 30, []))).Error);
        Assert.NotNull((await service.CreateAsync(new CreateTariffPlanRequest("P", -1, "UAH", 30, []))).Error);
        Assert.NotNull((await service.CreateAsync(new CreateTariffPlanRequest("P", 10, "GBP", 30, []))).Error);
        Assert.NotNull((await service.CreateAsync(new CreateTariffPlanRequest("P", 10, "UAH", 0, []))).Error);
        Assert.NotNull((await service.CreateAsync(new CreateTariffPlanRequest("P", 10, "UAH", 30, [Guid.NewGuid()]))).Error);

        var featureId = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var created = await service.CreateAsync(new CreateTariffPlanRequest("Business", 299m, "eur", 30, [featureId]));
        Assert.NotNull(created.Response);
        Assert.True((await service.CreateAsync(new CreateTariffPlanRequest("Business", 299m, "EUR", 30, []))).Conflict);

        // Update edge cases
        var id = created.Response!.Id;
        var entity = await db.TariffPlans.SingleAsync(p => p.Id == id);
        entity.RowVersion = [1, 2, 3, 4];
        await db.SaveChangesAsync();
        var validRowVersion = Convert.ToBase64String(entity.RowVersion);

        Assert.Null((await service.UpdateAsync(Guid.NewGuid(), new UpdateTariffPlanRequest("X", 1, "UAH", 1, [], true, validRowVersion))).Response);
        Assert.True((await service.UpdateAsync(id, new UpdateTariffPlanRequest("BusinessUpdated", 399m, "EUR", 30, [], true, ""))).Conflict);
        Assert.True((await service.UpdateAsync(id, new UpdateTariffPlanRequest("BusinessUpdated", 399m, "EUR", 30, [], true, "bad-base64!"))).Conflict);

        var updated = await service.UpdateAsync(id, new UpdateTariffPlanRequest("BusinessPlus", 399m, "USD", 60, [], false, validRowVersion));
        Assert.Equal("BusinessPlus", updated.Response?.Name);

        var page = await service.GetPageAsync(1, 10, isActive: false);
        Assert.Contains(page.Items, x => x.Id == id);
        Assert.NotNull(await service.GetByIdAsync(id, false));
        Assert.Null(await service.GetByIdAsync(id, true));

        var deleted = await service.DeleteAsync(id);
        Assert.True(deleted.Found);
        Assert.False(deleted.InUse);
    }

    [Fact]
    public async Task ResumesAndAdminTemplatesControllers_CoverClaimUpdateCustomizationAndUploadBranches()
    {
        var userId = Guid.NewGuid();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "Test"));
        var guestMock = new Mock<IGuestResumeService>();
        var resumeMock = new Mock<IResumeService>();
        var blobMock = new Mock<IBlobStorageService>();

        var ctrl = new ResumesController(guestMock.Object, resumeMock.Object, blobMock.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } }
        };

        // ClaimDraft branches
        var draftId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        Assert.IsType<BadRequestObjectResult>(await ctrl.ClaimDraft(new ClaimDraftRequest(Guid.Empty, sessionId), CancellationToken.None));
        Assert.IsType<NotFoundObjectResult>(await ctrl.ClaimDraft(new ClaimDraftRequest(draftId, sessionId), CancellationToken.None));
        ctrl.HttpContext.Request.Headers.Cookie = $"GuestSessionId={sessionId}";
        guestMock.Setup(g => g.ClaimDraftAsync(draftId, sessionId, userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ServiceResult<ResumeMaker.Application.DTOs.Responses.ClaimDraftResponse>(
                new ResumeMaker.Application.DTOs.Responses.ClaimDraftResponse(draftId, true), null));
        Assert.IsType<OkObjectResult>(await ctrl.ClaimDraft(new ClaimDraftRequest(draftId, sessionId), CancellationToken.None));

        // UploadPhoto branches
        Assert.IsType<BadRequestObjectResult>(await ctrl.UploadPhoto(Guid.NewGuid(), null, 0, 0, 10, 10));
        var badFormFile = new FormFile(new MemoryStream([1, 2, 3]), 0, 3, "file", "a.png") { Headers = new HeaderDictionary(), ContentType = "image/png" };
        Assert.IsType<BadRequestObjectResult>(await ctrl.UploadPhoto(Guid.NewGuid(), badFormFile, 0, 0, 10, 10, 1, "{bad-json"));

        // Customization & CRUD endpoints
        resumeMock.Setup(r => r.UpdateFontAsync(userId, draftId, It.IsAny<UpdateResumeFontRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ArgumentException("Bad font"));
        Assert.IsType<BadRequestObjectResult>(await ctrl.UpdateFont(draftId, new UpdateResumeFontRequest { FontFamily = "Bad" }, CancellationToken.None));

        resumeMock.Setup(r => r.UpdateBlocksOrderAsync(userId, draftId, It.IsAny<UpdateResumeBlocksOrderRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ResumeMaker.Application.DTOs.Response.ResumeDetailsResponse?)null);
        Assert.IsType<NotFoundObjectResult>(await ctrl.UpdateBlocksOrder(draftId, new UpdateResumeBlocksOrderRequest(), CancellationToken.None));

        resumeMock.Setup(r => r.AutosaveAsync(userId, draftId, It.IsAny<AutosaveResumeRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        Assert.IsType<NoContentResult>(await ctrl.Autosave(draftId, new AutosaveResumeRequest(), CancellationToken.None));
        Assert.IsType<NotFoundObjectResult>(await ctrl.Delete(draftId, CancellationToken.None));
        Assert.IsType<NotFoundObjectResult>(await ctrl.GetVersions(draftId, CancellationToken.None));
        Assert.IsType<NotFoundObjectResult>(await ctrl.RestoreVersion(draftId, 1, CancellationToken.None));
        Assert.IsType<NotFoundObjectResult>(await ctrl.Publish(draftId, CancellationToken.None));

        // AdminTemplatesController GetById / Update / Create error branches
        var adminTplMock = new Mock<IAdminTemplateService>();
        var adminTplCtrl = new AdminTemplatesController(adminTplMock.Object, blobMock.Object, Mock.Of<IOutputCacheStore>());
        Assert.IsType<NotFoundResult>(await adminTplCtrl.GetById(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await adminTplCtrl.GetLayout(Guid.NewGuid()));
        Assert.IsType<BadRequestObjectResult>(await adminTplCtrl.Create(null, null, null, CancellationToken.None));
        Assert.IsType<BadRequestObjectResult>(await adminTplCtrl.Create(badFormFile, badFormFile, "{bad", CancellationToken.None));
        adminTplMock.Setup(a => a.UpdateAsync(draftId, It.IsAny<UpdateAdminTemplateRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((null, "TEMPLATE_NOT_READY", true));
        Assert.IsType<ConflictObjectResult>(await adminTplCtrl.Update(draftId, new UpdateAdminTemplateRequest("N", "d", "c", false, true, false, "classic-v1", "1")));
    }
}
