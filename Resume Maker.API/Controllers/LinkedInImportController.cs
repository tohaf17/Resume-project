using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResumeMaker.Application.DTOs.Integrations;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.Interfaces.Services;

namespace Resume_Maker.Controllers;

[ApiController]
[Authorize]
[Route("api/resumes/import/linkedin")]
public sealed class LinkedInImportController(ILinkedInImportService importService) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Import([FromBody] LinkedInImportRequest? request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId == Guid.Empty)
            return Unauthorized();

        try
        {
            var result = await importService.ImportAsync(userId, request ?? new LinkedInImportRequest(), cancellationToken);
            if (result is null)
                return NotFound(new { message = "Резюме не знайдено." });
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { code = "INVALID_IMPORT_REQUEST", message = ex.Message });
        }
        catch (IntegrationConflictException ex)
        {
            return Conflict(new { code = ex.ErrorCode, message = ex.Message });
        }
        catch (IntegrationUnavailableException ex)
        {
            if (ex.RetryAfterSeconds is { } retryAfter)
                Response.Headers.RetryAfter = retryAfter.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return StatusCode(ex.StatusCode, new { code = ex.ErrorCode, message = ex.Message });
        }
    }
}
