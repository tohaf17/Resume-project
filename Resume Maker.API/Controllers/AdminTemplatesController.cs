using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Interfaces.Services;

namespace Resume_Maker.Controllers;

[ApiController]
[Route("api/admin/templates")]
[Authorize(Roles = "Admin")]
public sealed class AdminTemplatesController(
    IAdminTemplateService templateService,
    IBlobStorageService blobStorage,
    IOutputCacheStore outputCacheStore) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    [HttpPost]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Create(
        IFormFile? layout,
        IFormFile? preview,
        [FromForm] string? metadata,
        CancellationToken cancellationToken)
    {
        if (layout is null || preview is null || string.IsNullOrWhiteSpace(metadata))
            return BadRequest(new { code = "INVALID_TEMPLATE_UPLOAD", message = "Потрібні layout, preview і metadata." });

        CreateAdminTemplateRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<CreateAdminTemplateRequest>(metadata, JsonOptions);
        }
        catch (JsonException)
        {
            return BadRequest(new { code = "INVALID_METADATA", message = "Metadata має бути коректним JSON." });
        }

        if (request is null)
            return BadRequest(new { code = "INVALID_METADATA", message = "Metadata не може бути порожнім." });

        await using var layoutStream = layout.OpenReadStream();
        await using var previewStream = preview.OpenReadStream();
        var result = await templateService.CreateAsync(
            request,
            layoutStream,
            layout.ContentType,
            previewStream,
            preview.ContentType,
            cancellationToken);

        if (result.Conflict)
            return Conflict(new { code = "TEMPLATE_CONFLICT", message = result.Error });
        if (result.Response is null)
            return BadRequest(new { code = "INVALID_TEMPLATE", message = result.Error });

        await outputCacheStore.EvictByTagAsync("public-content", cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = result.Response.Id }, result.Response);
    }

    [HttpGet]
    public async Task<IActionResult> GetPage(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool? isPublished = null,
        [FromQuery] string? category = null,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return BadRequest(new { code = "INVALID_PAGING", message = "pageSize має бути від 1 до 100." });

        return Ok(await templateService.GetPageAsync(page, pageSize, isPublished, category, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken = default)
    {
        var template = await templateService.GetByIdAsync(id, cancellationToken);
        return template is null ? NotFound() : Ok(template);
    }

    [HttpGet("{id:guid}/layout")]
    public async Task<IActionResult> GetLayout(Guid id, CancellationToken cancellationToken = default)
    {
        var key = await templateService.GetLayoutBlobKeyAsync(id, cancellationToken);
        if (string.IsNullOrWhiteSpace(key))
            return NotFound();

        var layout = await blobStorage.OpenReadAsync(key, cancellationToken);
        return layout is null ? NotFound() : File(layout.Value.Content, "application/json");
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateAdminTemplateRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await templateService.UpdateAsync(id, request, cancellationToken);
        if (result.Response is null && result.Error is null)
            return NotFound();
        if (result.Conflict)
            return Conflict(new { code = result.Error == "TEMPLATE_NOT_READY" ? result.Error : "TEMPLATE_CONCURRENCY", message = result.Error });
        if (result.Response is null)
            return BadRequest(new { code = "INVALID_TEMPLATE", message = result.Error });

        await outputCacheStore.EvictByTagAsync("public-content", cancellationToken);
        return Ok(result.Response);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await templateService.DeleteAsync(id, cancellationToken);
        if (!result.Found)
            return NotFound();
        if (result.InUse)
            return Conflict(new { code = "TEMPLATE_IN_USE", message = result.Error });

        await outputCacheStore.EvictByTagAsync("public-content", cancellationToken);
        return NoContent();
    }
}
