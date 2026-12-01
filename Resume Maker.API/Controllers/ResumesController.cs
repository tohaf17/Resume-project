using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Response;
using ResumeMaker.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;

namespace Resume_Maker.Controllers;

[ApiController]
[Authorize]
[Route("api/resumes")]
public sealed class ResumesController(IGuestResumeService guestResumes, IResumeService resumeService) : ControllerBase
{
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        var deleted = await resumeService.DeleteAsync(userId, id, cancellationToken);
        if (!deleted)
            return NotFound(new { message = "Резюме не знайдено." });

        return NoContent();
    }

    [HttpPatch("{id:guid}/autosave")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Autosave(
        Guid id,
        [FromBody] AutosaveResumeRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        try
        {
            var updated = await resumeService.AutosaveAsync(userId, id, request, cancellationToken);
            if (!updated)
                return NotFound(new { message = "Резюме не знайдено." });

            return NoContent();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(ResumeDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateResumeRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        try
        {
            var result = await resumeService.UpdateAsync(userId, id, request, cancellationToken);
            if (result is null)
                return NotFound(new { message = "Резюме не знайдено." });

            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ResumeDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        var result = await resumeService.GetByIdAsync(userId, id, cancellationToken);
        if (result is null)
            return NotFound(new { message = "Резюме не знайдено." });

        return Ok(result);
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ResumeListItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        var result = await resumeService.GetUserResumesAsync(userId, cancellationToken);
        return Ok(result);
    }

    [HttpPost]
    [ProducesResponseType(typeof(CreateResumeResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Create(
        [FromBody] CreateResumeRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        try
        {
            var result = await resumeService.CreateAsync(userId, request, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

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
