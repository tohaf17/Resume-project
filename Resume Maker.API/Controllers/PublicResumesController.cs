using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResumeMaker.Application.DTOs.Response;
using ResumeMaker.Application.Interfaces.Services;

namespace Resume_Maker.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/public/resumes")]
public sealed class PublicResumesController(IResumeService resumeService) : ControllerBase
{
    [HttpGet("{slug}")]
    [ProducesResponseType(typeof(PublicResumeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetBySlug(
        string slug,
        CancellationToken cancellationToken)
    {
        var result = await resumeService.GetPublicBySlugAsync(slug, cancellationToken);
        if (result is null)
            return NotFound(new { message = "Публічне резюме не знайдено." });

        return Ok(result);
    }
}