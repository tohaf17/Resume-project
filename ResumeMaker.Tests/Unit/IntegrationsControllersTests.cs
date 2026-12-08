using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Resume_Maker.Controllers;
using ResumeMaker.API.Controllers;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Application.DTOs.Integrations;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Tests.Support;
using Xunit;

namespace ResumeMaker.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class IntegrationsControllersTests
{
    private readonly Guid _actorId = Guid.NewGuid();
    private readonly Mock<IOAuthIntegrationService> _oauth = new();
    private readonly Mock<ILinkedInImportService> _linkedIn = new();
    private readonly Mock<IResumeExportService> _export = new();

    public IntegrationsControllersTests()
    {
        IntegrationProvider parsed;
        _oauth.Setup(s => s.TryParseProvider("linkedin", out parsed))
            .Callback(new TryParseCallback((string? _, out IntegrationProvider p) => p = IntegrationProvider.LinkedIn))
            .Returns(true);
        _oauth.Setup(s => s.TryParseProvider("unknown", out parsed)).Returns(false);
    }

    private delegate void TryParseCallback(string? slug, out IntegrationProvider provider);

    private static DefaultHttpContext BuildHttpContext(Guid? userId, string role = "User", string? cookie = null)
    {
        var context = new DefaultHttpContext();
        if (userId.HasValue)
        {
            var identity = new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString()), new Claim(ClaimTypes.Role, role)],
                "Test");
            context.User = new ClaimsPrincipal(identity);
        }
        if (cookie is not null)
            context.Request.Headers.Cookie = $"OAuthSessionBinding={cookie}";
        return context;
    }

    [Fact]
    public void DataProtectionTokenProtector_RoundTripsAndRejectsTamperedCiphertext()
    {
        var protector = TestDb.CreateTokenProtector();
        var protectedText = protector.Protect("sensitive-oauth-token");

        Assert.NotEqual("sensitive-oauth-token", protectedText);
        Assert.Equal("sensitive-oauth-token", protector.Unprotect(protectedText));
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(protectedText + "tamper"));
    }

    [Fact]
    public async Task AdminIntegrationsController_HandlesConnectCallbackDisconnectAndErrors()
    {
        var controller = new AdminIntegrationsController(_oauth.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = BuildHttpContext(_actorId, "Admin", "bind-1") }
        };

        Assert.IsType<NotFoundObjectResult>(await controller.ConnectRedirect("unknown", null, CancellationToken.None));
        Assert.IsType<NotFoundObjectResult>(await controller.ConnectUrl("unknown", null, CancellationToken.None));
        Assert.IsType<NotFoundObjectResult>(await controller.Callback("unknown", "c", "s", null, CancellationToken.None));
        Assert.IsType<NotFoundObjectResult>(await controller.Disconnect("unknown", CancellationToken.None));

        _oauth.Setup(s => s.GetAdminIntegrationsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new AdminIntegrationStatusDto("LinkedIn", true, true, DateTime.UtcNow, null, "Connected")]);
        Assert.IsType<OkObjectResult>(await controller.GetAll(CancellationToken.None));

        _oauth.Setup(s => s.StartConnectAsync(_actorId, "Admin", IntegrationProvider.LinkedIn, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StartOAuthConnectResult("https://li/auth", "bind-1", DateTime.UtcNow.AddMinutes(10)));
        var redirect = Assert.IsType<RedirectResult>(await controller.ConnectRedirect("linkedin", null, CancellationToken.None));
        Assert.Equal("https://li/auth", redirect.Url);

        var okUrl = Assert.IsType<OkObjectResult>(await controller.ConnectUrl("linkedin", null, CancellationToken.None));
        Assert.IsType<StartOAuthConnectResponse>(okUrl.Value);

        _oauth.Setup(s => s.StartConnectAsync(_actorId, "Admin", IntegrationProvider.LinkedIn, "https://evil.test", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OAuthStateValidationException("INVALID_REDIRECT_PATH", "Bad"));
        Assert.IsType<BadRequestObjectResult>(await controller.ConnectUrl("linkedin", new StartOAuthConnectRequest("https://evil.test"), CancellationToken.None));

        _oauth.Setup(s => s.HandleCallbackAsync(IntegrationProvider.LinkedIn, "Admin", "c", "s", null, "bind-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OAuthCallbackResult(true, "http://localhost:3000/admin/integrations?result=connected", "connected"));
        Assert.IsType<RedirectResult>(await controller.Callback("linkedin", "c", "s", null, CancellationToken.None));

        _oauth.Setup(s => s.HandleCallbackAsync(IntegrationProvider.LinkedIn, "Admin", "c", "bad", null, "bind-1", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OAuthStateValidationException("OAUTH_STATE_INVALID", "Bad state"));
        Assert.IsType<BadRequestObjectResult>(await controller.Callback("linkedin", "c", "bad", null, CancellationToken.None));

        Assert.IsType<NoContentResult>(await controller.Disconnect("linkedin", CancellationToken.None));
    }

    [Fact]
    public async Task IntegrationsController_HandlesUserConnectCallbackAccountStatusAndDisconnect()
    {
        var controller = new IntegrationsController(_oauth.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = BuildHttpContext(_actorId, "User", "bind-u") }
        };

        _oauth.Setup(s => s.StartConnectAsync(_actorId, "User", IntegrationProvider.LinkedIn, null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IntegrationConflictException("INTEGRATION_DISABLED", "Disabled"));
        Assert.IsType<ConflictObjectResult>(await controller.StartConnect("linkedin", null, CancellationToken.None));
        Assert.IsType<ConflictObjectResult>(await controller.ConnectRedirect("linkedin", null, CancellationToken.None));

        _oauth.Setup(s => s.StartConnectAsync(_actorId, "User", IntegrationProvider.LinkedIn, "/editor", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StartOAuthConnectResult("https://li/user", "bind-u", DateTime.UtcNow.AddMinutes(10)));
        Assert.IsType<OkObjectResult>(await controller.StartConnect("linkedin", new StartOAuthConnectRequest("/editor"), CancellationToken.None));

        _oauth.Setup(s => s.GetUserIntegrationsAsync(_actorId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        Assert.IsType<OkObjectResult>(await controller.GetAccountIntegrations(CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.DisconnectAccountIntegration("linkedin", CancellationToken.None));
    }

    [Fact]
    public async Task LinkedInImportController_MapsResponsesAndRetryAfterHeader()
    {
        var controller = new LinkedInImportController(_linkedIn.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = BuildHttpContext(_actorId) }
        };

        _linkedIn.Setup(s => s.ImportAsync(_actorId, It.IsAny<LinkedInImportRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LinkedInImportResponse?)null);
        Assert.IsType<NotFoundObjectResult>(await controller.Import(new LinkedInImportRequest(Guid.NewGuid()), CancellationToken.None));

        _linkedIn.Setup(s => s.ImportAsync(_actorId, It.IsAny<LinkedInImportRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IntegrationUnavailableException("PROVIDER_RATE_LIMITED", "429", 429, 45));
        var rateLimited = Assert.IsType<ObjectResult>(await controller.Import(new LinkedInImportRequest(), CancellationToken.None));
        Assert.Equal(429, rateLimited.StatusCode);
        Assert.Equal("45", controller.Response.Headers.RetryAfter.ToString());

        _linkedIn.Setup(s => s.ImportAsync(_actorId, It.IsAny<LinkedInImportRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LinkedInImportResponse("preview", false, null, new GuestPersonalInfoDto { FullName = "Ivan" }, ["fullName"], []));
        Assert.IsType<OkObjectResult>(await controller.Import(new LinkedInImportRequest(), CancellationToken.None));
    }

    [Fact]
    public async Task ResumeExportController_ExportGoogleDrive_ValidatesHeadersFormatsAndStatuses()
    {
        var resumeId = Guid.NewGuid();
        var ctx = BuildHttpContext(_actorId);
        var controller = new ResumeExportController(_export.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = ctx }
        };

        Assert.IsType<BadRequestObjectResult>(await controller.ExportGoogleDrive(resumeId, new GoogleDriveExportRequest("pdf"), CancellationToken.None));

        ctx.Request.Headers["Idempotency-Key"] = "idem-1";
        Assert.IsType<BadRequestObjectResult>(await controller.ExportGoogleDrive(resumeId, new GoogleDriveExportRequest("txt"), CancellationToken.None));

        _export.Setup(s => s.EnqueueGoogleDriveExportAsync(_actorId, resumeId, ExportFormat.Docx, "idem-1", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new FeatureNotAvailableException("EXPORT_DOCX"));
        var forbidden = Assert.IsType<ObjectResult>(await controller.ExportGoogleDrive(resumeId, new GoogleDriveExportRequest("docx"), CancellationToken.None));
        Assert.Equal(403, forbidden.StatusCode);

        _export.Setup(s => s.EnqueueGoogleDriveExportAsync(_actorId, resumeId, ExportFormat.Pdf, "idem-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EnqueueExportResponse { JobId = Guid.NewGuid(), Status = "Queued" });
        Assert.IsType<AcceptedResult>(await controller.ExportGoogleDrive(resumeId, new GoogleDriveExportRequest("pdf"), CancellationToken.None));
    }
}
