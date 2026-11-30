//added
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Cryptography;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Enums;

namespace Resume_Maker.Controllers;

[ApiController]
[Route("api/analytics/registration-prompt")]
[AllowAnonymous]
public sealed class RegistrationPromptAnalyticsController : ControllerBase
{
    private readonly IRegistrationPromptAnalyticsService _analyticsService;

    public RegistrationPromptAnalyticsController(IRegistrationPromptAnalyticsService analyticsService)
    {
        _analyticsService = analyticsService ?? throw new ArgumentNullException(nameof(analyticsService));
    }

    [HttpPost]
    [RequestSizeLimit(4096)]
    public async Task<ActionResult<TrackRegistrationPromptResponse>> TrackAsync(
        [FromBody] TrackRegistrationPromptRequest request,
        CancellationToken cancellationToken = default)
    {
        var (response, error) = await _analyticsService.TrackAsync(request, cancellationToken);
        if (error is not null)
            return BadRequest(new { message = error });

        return StatusCode(StatusCodes.Status201Created, response);
    }

    [HttpPost("/api/analytics/events")]
    [RequestSizeLimit(4096)]
    public async Task<ActionResult<TrackRegistrationPromptResponse>> TrackEventAsync(
        RegistrationPromptShownRequest request, CancellationToken cancellationToken)
    {
        if (request.EventType != "RegistrationPromptShown" || request.Trigger != "5min_active")
            return BadRequest(new { message = "Недійсний тип або тригер події." });

        if (!Guid.TryParse(Request.Cookies[GuestResumesController.GuestSessionCookieName], out var sessionId)
            || sessionId == Guid.Empty
            || (request.GuestSessionId.HasValue && request.GuestSessionId != sessionId))
            return BadRequest(new { message = "Недійсна гостьова сесія." });

        var anonymousSessionId = Convert.ToHexString(SHA256.HashData(sessionId.ToByteArray()));
        var (response, error) = await _analyticsService.TrackAsync(
            new TrackRegistrationPromptRequest(RegistrationPromptEventType.Shown, request.Trigger,
                AnonymousSessionId: anonymousSessionId), cancellationToken);
        if (error is not null)
            return BadRequest(new { message = error });

        return StatusCode(StatusCodes.Status201Created, response);
    }
}
