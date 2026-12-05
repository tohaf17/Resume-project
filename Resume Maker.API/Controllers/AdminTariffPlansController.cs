using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Interfaces.Services;

namespace Resume_Maker.Controllers;

[ApiController]
[Route("api/admin/tariff-plans")]
[Authorize(Roles = "Admin")]
public sealed class AdminTariffPlansController(
    ITariffPlanService tariffPlanService,
    IOutputCacheStore outputCacheStore) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateTariffPlanRequest request, CancellationToken cancellationToken = default)
    {
        var result = await tariffPlanService.CreateAsync(request, cancellationToken);
        if (result.Conflict) return Conflict(new { code = "TARIFF_CONFLICT", message = result.Error });
        if (result.Response is null) return BadRequest(new { code = "INVALID_TARIFF", message = result.Error });
        await outputCacheStore.EvictByTagAsync("public-content", cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = result.Response.Id }, result.Response);
    }

    [HttpGet]
    public async Task<IActionResult> GetPage([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] bool? isActive = null, CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return BadRequest(new { code = "INVALID_PAGING" });
        return Ok(await tariffPlanService.GetPageAsync(page, pageSize, isActive, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await tariffPlanService.GetByIdAsync(id, false, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateTariffPlanRequest request, CancellationToken cancellationToken = default)
    {
        var result = await tariffPlanService.UpdateAsync(id, request, cancellationToken);
        if (result.Response is null && result.Error is null) return NotFound();
        if (result.Conflict) return Conflict(new { code = "TARIFF_CONCURRENCY", message = result.Error });
        if (result.Response is null) return BadRequest(new { code = "INVALID_TARIFF", message = result.Error });
        await outputCacheStore.EvictByTagAsync("public-content", cancellationToken);
        return Ok(result.Response);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await tariffPlanService.DeleteAsync(id, cancellationToken);
        if (!result.Found) return NotFound();
        if (result.InUse) return Conflict(new { code = result.Error, message = "Тариф використовується." });
        await outputCacheStore.EvictByTagAsync("public-content", cancellationToken);
        return NoContent();
    }
}
