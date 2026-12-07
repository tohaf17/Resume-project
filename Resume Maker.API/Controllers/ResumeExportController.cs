using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.API.Controllers;

[ApiController]
[Authorize]
[Route("api/resumes/{id:guid}/export")]
public sealed class ResumeExportController(IResumeExportService exportService) : ControllerBase
{
    [HttpGet("{jobId:guid}/status")]
    public async Task<IActionResult> GetStatus(
        Guid id,
        Guid jobId,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var status = await exportService.GetJobStatusAsync(userId, id, jobId, cancellationToken);
        if (status is null)
            return NotFound(new { message = "Завдання експорту не знайдено." });

        return Ok(status);
    }

    [HttpPost("docx")]
    public async Task<IActionResult> ExportDocx(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        EnqueueExportResponse? result;
        try
        {
            result = await exportService.EnqueueExportAsync(userId, id, ExportFormat.Docx, cancellationToken);
        }
        catch (FeatureNotAvailableException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { code = "FEATURE_NOT_AVAILABLE", feature = ex.FeatureCode });
        }
        if (result is null)
            return NotFound(new { message = "Резюме не знайдено." });

        return Accepted(result);
    }

    [HttpPost("pdf")]
    public async Task<IActionResult> ExportPdf(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await exportService.EnqueueExportAsync(userId, id, ExportFormat.Pdf, cancellationToken);
        if (result is null)
            return NotFound(new { message = "Резюме не знайдено." });

        return Accepted(result);
    }

    [HttpPost("google-drive")]
    public async Task<IActionResult> ExportGoogleDrive(
        Guid id,
        [FromBody] ResumeMaker.Application.DTOs.Integrations.GoogleDriveExportRequest? request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var idempotencyKey = Request.Headers["Idempotency-Key"].ToString();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return BadRequest(new { code = "IDEMPOTENCY_KEY_REQUIRED", message = "Заголовок Idempotency-Key є обов'язковим." });

        ExportFormat format;
        switch (request?.Format?.Trim().ToLowerInvariant())
        {
            case "pdf": format = ExportFormat.Pdf; break;
            case "docx": format = ExportFormat.Docx; break;
            default:
                return BadRequest(new { code = "INVALID_FORMAT", message = "format має бути 'pdf' або 'docx'." });
        }

        try
        {
            var result = await exportService.EnqueueGoogleDriveExportAsync(userId, id, format, idempotencyKey, cancellationToken);
            if (result is null)
                return NotFound(new { message = "Резюме не знайдено." });
            return Accepted(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { code = "IDEMPOTENCY_KEY_REQUIRED", message = ex.Message });
        }
        catch (FeatureNotAvailableException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { code = "FEATURE_NOT_AVAILABLE", feature = ex.FeatureCode });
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

    private bool TryGetUserId(out Guid userId)
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(raw, out userId);
    }
}
