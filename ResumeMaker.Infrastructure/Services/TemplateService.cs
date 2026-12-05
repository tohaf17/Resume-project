//added
using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.DTOs.Responses;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.Services;

public sealed class TemplateService : ITemplateService
{
    private readonly AppDbContext _dbContext;
    private readonly IBlobStorageService _blobStorageService;

    public TemplateService(AppDbContext dbContext, IBlobStorageService blobStorageService)
    {
        _dbContext = dbContext;
        _blobStorageService = blobStorageService;
    }

    public async Task<IReadOnlyList<TemplateSummaryResponse>> GetGalleryAsync(
        string? category = null,
        bool? isPremium = null,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.ResumeTemplates
            .AsNoTracking()
            .Where(t => t.IsActive && t.IsPublished);

        if (!string.IsNullOrWhiteSpace(category))
        {
            var trimmedCategory = category.Trim();
            query = query.Where(t => t.Category == trimmedCategory);
        }

        if (isPremium.HasValue)
        {
            query = query.Where(t => t.IsPremium == isPremium.Value);
        }

        return await query
            .OrderBy(t => t.IsPremium)
            .ThenBy(t => t.Name)
            .Select(t => new TemplateSummaryResponse(
                t.Id,
                t.Name,
                t.Slug,
                t.Category,
                t.PreviewImageUrl,
                t.IsPremium))
            .ToListAsync(cancellationToken);
    }

    public async Task<TemplateDetailsResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.ResumeTemplates
            .AsNoTracking()
            .Where(t => t.IsActive && t.IsPublished && t.Id == id)
            .Select(t => new TemplateDetailsResponse(
                t.Id,
                t.Name,
                t.Slug,
                t.Description,
                t.Category,
                t.PreviewImageUrl,
                t.StructureSchemaJson,
                t.IsPremium))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<(Stream Content, string ContentType)?> GetPreviewAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var blobKey = await _dbContext.ResumeTemplates
            .AsNoTracking()
            .Where(t => t.Id == id && t.IsActive && t.IsPublished && t.PreviewBlobKey != "")
            .Select(t => t.PreviewBlobKey)
            .FirstOrDefaultAsync(cancellationToken);

        return string.IsNullOrWhiteSpace(blobKey)
            ? null
            : await _blobStorageService.OpenReadAsync(blobKey, cancellationToken);
    }
}
