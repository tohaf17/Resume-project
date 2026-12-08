using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResumeMaker.Application.DTOs.Integrations;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.Interfaces.Services;

namespace Resume_Maker.Controllers;

[ApiController]
[Route("api")]
public sealed class IntegrationsController(IOAuthIntegrationService integrationService) : ControllerBase
{
    [HttpPost("integrations/{provider}/connect")]
    [Authorize]
    public async Task<IActionResult> StartConnect(
        string provider,
        [FromBody] StartOAuthConnectRequest? request,
        CancellationToken cancellationToken)
    {
        if (!integrationService.TryParseProvider(provider, out var parsedProvider))
            return NotFound(new { code = "INTEGRATION_NOT_FOUND", message = "Невідомий провайдер інтеграції." });

        if (!OAuthControllerSupport.TryGetUserId(User, out var userId))
            return Unauthorized();

        try
        {
            var result = await integrationService.StartConnectAsync(
                userId,
                "User",
                parsedProvider,
                request?.RedirectPath,
                cancellationToken);

            OAuthControllerSupport.AppendSessionCookie(Response, Request, result.SessionBindingToken, result.ExpiresAt);
            return Ok(new StartOAuthConnectResponse(result.AuthorizationUrl));
        }
        catch (IntegrationConflictException ex)
        {
            return Conflict(new { code = ex.ErrorCode, message = ex.Message });
        }
        catch (OAuthStateValidationException ex)
        {
            return BadRequest(new { code = ex.ErrorCode, message = ex.Message });
        }
    }

    [HttpGet("integrations/{provider}/connect")]
    [Authorize]
    public async Task<IActionResult> ConnectRedirect(
        string provider,
        [FromQuery] string? redirectPath,
        CancellationToken cancellationToken)
    {
        if (!integrationService.TryParseProvider(provider, out var parsedProvider))
            return NotFound(new { code = "INTEGRATION_NOT_FOUND", message = "Невідомий провайдер інтеграції." });

        if (!OAuthControllerSupport.TryGetUserId(User, out var userId))
            return Unauthorized();

        try
        {
            var result = await integrationService.StartConnectAsync(
                userId,
                "User",
                parsedProvider,
                redirectPath,
                cancellationToken);

            OAuthControllerSupport.AppendSessionCookie(Response, Request, result.SessionBindingToken, result.ExpiresAt);
            return Redirect(result.AuthorizationUrl);
        }
        catch (IntegrationConflictException ex)
        {
            return Conflict(new { code = ex.ErrorCode, message = ex.Message });
        }
        catch (OAuthStateValidationException ex)
        {
            return BadRequest(new { code = ex.ErrorCode, message = ex.Message });
        }
    }

    [HttpGet("integrations/{provider}/callback")]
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
                "User",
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
        catch (IntegrationConflictException ex)
        {
            return Conflict(new { code = ex.ErrorCode, message = ex.Message });
        }
        catch (IntegrationUnavailableException ex)
        {
            return StatusCode(ex.StatusCode, new { code = ex.ErrorCode, message = ex.Message });
        }
    }

    [HttpGet("account/integrations")]
    [Authorize]
    public async Task<IActionResult> GetAccountIntegrations(CancellationToken cancellationToken)
    {
        if (!OAuthControllerSupport.TryGetUserId(User, out var userId))
            return Unauthorized();

        var items = await integrationService.GetUserIntegrationsAsync(userId, cancellationToken);
        return Ok(items);
    }

    [HttpDelete("account/integrations/{provider}")]
    [Authorize]
    public async Task<IActionResult> DisconnectAccountIntegration(string provider, CancellationToken cancellationToken)
    {
        if (!integrationService.TryParseProvider(provider, out var parsedProvider))
            return NotFound(new { code = "INTEGRATION_NOT_FOUND", message = "Невідомий провайдер інтеграції." });

        if (!OAuthControllerSupport.TryGetUserId(User, out var userId))
            return Unauthorized();

        await integrationService.DisconnectUserAsync(userId, parsedProvider, cancellationToken);
        return NoContent();
    }
}
