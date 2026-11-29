using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Interfaces.Services;

namespace Resume_Maker.Controllers;

[ApiController]
[Authorize]
[Route("api/resumes")]
public sealed class ResumesController(IGuestResumeService guestResumes) : ControllerBase
{
    [HttpPost("claim-draft")]
    public async Task<IActionResult> ClaimDraft(ClaimDraftRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();
        if (request.DraftId == Guid.Empty || request.GuestSessionId == Guid.Empty)
            return BadRequest(new { message = "Недійсний draftId або guestSessionId." });
        if (!Guid.TryParse(Request.Cookies[GuestResumesController.GuestSessionCookieName], out var sessionId) ||
            sessionId == Guid.Empty || (request.GuestSessionId.HasValue && sessionId != request.GuestSessionId))
            return NotFound(new { message = "Чернетку не знайдено." });

        var result = await guestResumes.ClaimDraftAsync(request.DraftId, sessionId, userId, cancellationToken);
        if (result.IsSuccess)
            return Ok(result.Data);

        var status = result.ErrorType switch
        {
            GuestResumeErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            GuestResumeErrorType.Gone => StatusCodes.Status410Gone,
            GuestResumeErrorType.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status404NotFound
        };
        return StatusCode(status, new { message = result.ErrorMessage });
    }
}
