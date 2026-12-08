using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResumeMaker.Application.DTOs.Integrations;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.Interfaces.Services;

namespace Resume_Maker.Controllers;

[ApiController]
[Route("api/admin/integrations")]
public sealed class AdminIntegrationsController(IOAuthIntegrationService integrationService) : ControllerBase
{
    public const string SessionCookieName = "OAuthSessionBinding";

    [HttpGet]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var items = await integrationService.GetAdminIntegrationsAsync(cancellationToken);
        return Ok(items);
    }

    [HttpGet("{provider}/connect")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ConnectRedirect(
        string provider,
        [FromQuery] string? redirectPath,
        CancellationToken cancellationToken)
    {
        if (!integrationService.TryParseProvider(provider, out var parsedProvider))
            return NotFound(new { code = "INTEGRATION_NOT_FOUND", message = "Невідомий провайдер інтеграції." });

        if (!OAuthControllerSupport.TryGetUserId(User, out var adminId))
            return Unauthorized();

        try
        {
            var result = await integrationService.StartConnectAsync(
                adminId,
                "Admin",
                parsedProvider,
                redirectPath,
                cancellationToken);

            OAuthControllerSupport.AppendSessionCookie(Response, Request, result.SessionBindingToken, result.ExpiresAt);
            return Redirect(result.AuthorizationUrl);
        }
        catch (OAuthStateValidationException ex)
        {
            return BadRequest(new { code = ex.ErrorCode, message = ex.Message });
        }
    }

    [HttpPost("{provider}/connect")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ConnectUrl(
        string provider,
        [FromBody] StartOAuthConnectRequest? request,
        CancellationToken cancellationToken)
    {
        if (!integrationService.TryParseProvider(provider, out var parsedProvider))
            return NotFound(new { code = "INTEGRATION_NOT_FOUND", message = "Невідомий провайдер інтеграції." });

        if (!OAuthControllerSupport.TryGetUserId(User, out var adminId))
            return Unauthorized();

        try
        {
            var result = await integrationService.StartConnectAsync(
                adminId,
                "Admin",
                parsedProvider,
                request?.RedirectPath,
                cancellationToken);

            OAuthControllerSupport.AppendSessionCookie(Response, Request, result.SessionBindingToken, result.ExpiresAt);
            return Ok(new StartOAuthConnectResponse(result.AuthorizationUrl));
        }
        catch (OAuthStateValidationException ex)
        {
            return BadRequest(new { code = ex.ErrorCode, message = ex.Message });
        }
    }

    [HttpGet("{provider}/callback")]
    [AllowAnonymous]
    public async Task<IActionResult> Callback(
        string provider,
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        CancellationToken cancellationToken)
    {
        if (!integrationService.TryParseProvider(provider, out var parsedProvider))
            return NotFound(new { code = "INTEGRATION_NOT_FOUND", message = "Невідомий провайдер інтеграції." });

        Request.Cookies.TryGetValue(OAuthControllerSupport.SessionCookieName, out var bindingCookie);
        try
        {
            var result = await integrationService.HandleCallbackAsync(
                parsedProvider,
                "Admin",
                code,
                state,
                error,
                bindingCookie,
                cancellationToken);

            Response.Cookies.Delete(OAuthControllerSupport.SessionCookieName);
            return Redirect(result.RedirectUrl);
        }
        catch (OAuthStateValidationException ex)
        {
            return BadRequest(new { code = ex.ErrorCode, message = ex.Message });
        }
        catch (IntegrationUnavailableException ex)
        {
            return StatusCode(ex.StatusCode, new { code = ex.ErrorCode, message = ex.Message });
        }
    }

    [HttpDelete("{provider}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Disconnect(string provider, CancellationToken cancellationToken)
    {
        if (!integrationService.TryParseProvider(provider, out var parsedProvider))
            return NotFound(new { code = "INTEGRATION_NOT_FOUND", message = "Невідомий провайдер інтеграції." });

        if (!OAuthControllerSupport.TryGetUserId(User, out var adminId))
            return Unauthorized();

        await integrationService.DisconnectAdminAsync(adminId, parsedProvider, cancellationToken);
        return NoContent();
    }
}
