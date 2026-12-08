using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Response;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Resume_Maker.Controllers;

[ApiController]
[Authorize]
[Route("api/resumes")]
public sealed class ResumesController(IGuestResumeService guestResumes, IResumeService resumeService, IBlobStorageService blobStorageService) : ControllerBase
{
    [HttpPatch("{id:guid}/customization/language")]
    [ProducesResponseType(typeof(ResumeDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateLanguage(
        Guid id,
        [FromBody] UpdateResumeLanguageRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        try
        {
            var result = await resumeService.UpdateLanguageAsync(userId, id, request, cancellationToken);
            if (result is null)
                return NotFound(new { message = "Резюме не знайдено." });

            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (FeatureNotAvailableException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { code = "FEATURE_NOT_AVAILABLE", feature = ex.FeatureCode });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpPatch("{id:guid}/customization/color")]
    [ProducesResponseType(typeof(ResumeDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateColor(
        Guid id,
        [FromBody] UpdateResumeColorRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        try
        {
            var result = await resumeService.UpdateColorAsync(userId, id, request, cancellationToken);
            if (result is null)
                return NotFound(new { message = "Резюме не знайдено." });

            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (FeatureNotAvailableException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { code = "FEATURE_NOT_AVAILABLE", feature = ex.FeatureCode });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpPatch("{id:guid}/customization/font")]
    [ProducesResponseType(typeof(ResumeDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateFont(
        Guid id,
        [FromBody] UpdateResumeFontRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        try
        {
            var result = await resumeService.UpdateFontAsync(userId, id, request, cancellationToken);
            if (result is null)
                return NotFound(new { message = "Резюме не знайдено." });

            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (FeatureNotAvailableException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { code = "FEATURE_NOT_AVAILABLE", feature = ex.FeatureCode });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpPatch("{id:guid}/customization/blocks-order")]
    [ProducesResponseType(typeof(ResumeDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateBlocksOrder(
        Guid id,
        [FromBody] UpdateResumeBlocksOrderRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        try
        {
            var result = await resumeService.UpdateBlocksOrderAsync(userId, id, request, cancellationToken);
            if (result is null)
                return NotFound(new { message = "Резюме не знайдено." });

            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (FeatureNotAvailableException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { code = "FEATURE_NOT_AVAILABLE", feature = ex.FeatureCode });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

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

    // US7E2
    [HttpPost("{id:guid}/photo")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType(typeof(UploadResumePhotoResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UploadPhoto(
        Guid id,
        IFormFile? file,
        [FromForm] double x,
        [FromForm] double y,
        [FromForm] double width,
        [FromForm] double height,
        [FromForm] double zoom = 1.0,
        [FromForm] string? cropping = null,
        CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        if (file is null || file.Length == 0)
            return BadRequest(new { message = "Файл зображення обов'язковий." });

        var cropDto = new PhotoCroppingDto
        {
            X = x,
            Y = y,
            Width = width,
            Height = height,
            Zoom = zoom <= 0 ? 1.0 : zoom
        };

        if (!string.IsNullOrWhiteSpace(cropping))
        {
            try
            {
                var parsed = System.Text.Json.JsonSerializer.Deserialize<PhotoCroppingDto>(
                    cropping,
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (parsed is not null)
                {
                    cropDto = parsed;
                }
            }
            catch (System.Text.Json.JsonException)
            {
                return BadRequest(new { message = "Некоректний формат JSON у полі cropping." });
            }
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var result = await resumeService.UploadPhotoAsync(
                userId, id, stream, file.ContentType, file.Length, cropDto, cancellationToken);

            if (result is null)
                return NotFound(new { message = "Резюме не знайдено." });

            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [AllowAnonymous]
    [HttpGet("photo-blob")]
    public async Task<IActionResult> GetPhotoBlob(
        [FromQuery] string key,
        [FromQuery] long exp,
        [FromQuery] string sig,
        CancellationToken cancellationToken)
    {
        if (!blobStorageService.ValidateSignedUrl(key, exp, sig))
            return Unauthorized(new { message = "Недійсне або прострочене посилання на фото." });

        var blob = await blobStorageService.OpenReadAsync(key, cancellationToken);
        if (blob is null)
            return NotFound();

        if (blob.Value.ContentType is "application/pdf" or "application/vnd.openxmlformats-officedocument.wordprocessingml.document" ||
            key.StartsWith("exports/", StringComparison.OrdinalIgnoreCase))
        {
            return File(blob.Value.Content, blob.Value.ContentType, Path.GetFileName(key));
        }

        return File(blob.Value.Content, blob.Value.ContentType);
    }

    // US8E2
    [HttpGet("{id:guid}/versions")]
    [ProducesResponseType(typeof(IReadOnlyList<ResumeVersionItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetVersions(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        var versions = await resumeService.GetVersionsAsync(userId, id, cancellationToken);
        if (versions is null)
            return NotFound(new { message = "Резюме не знайдено." });

        return Ok(versions);
    }

    // US9E2
    [HttpPost("{id:guid}/versions/{versionNumber:int}/restore")]
    [ProducesResponseType(typeof(ResumeDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RestoreVersion(
        Guid id,
        int versionNumber,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        var restored = await resumeService.RestoreVersionAsync(userId, id, versionNumber, cancellationToken);
        if (restored is null)
            return NotFound(new { message = "Резюме або вказану версію не знайдено." });

        return Ok(restored);
    }

    // US10E2
    [HttpPost("{id:guid}/publish")]
    [ProducesResponseType(typeof(PublishResumeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Publish(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        var result = await resumeService.PublishAsync(userId, id, cancellationToken);
        if (result is null)
            return NotFound(new { message = "Резюме не знайдено." });

        return Ok(result);
    }
}
