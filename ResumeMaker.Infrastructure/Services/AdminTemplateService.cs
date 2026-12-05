using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.Services;

public sealed class AdminTemplateService(
    AppDbContext dbContext,
    IBlobStorageService blobStorage,
    TimeProvider timeProvider) : IAdminTemplateService
{
    private const int MaxLayoutBytes = 1 * 1024 * 1024;
    private const int MaxPreviewBytes = 5 * 1024 * 1024;
    private static readonly Regex SlugPattern = new("^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.Compiled);
    private static readonly HashSet<string> AllowedLayoutKeys =
        ["schemaVersion", "columns", "theme", "blocks", "fonts", "colors", "layout"];
    private static readonly HashSet<string> SupportedRenderers =
        ["classic-v1", "modern-two-column-v1", "executive-v1"];

    public async Task<(AdminTemplateResponse? Response, string? Error, bool Conflict)> CreateAsync(
        CreateAdminTemplateRequest request,
        Stream layout,
        string layoutContentType,
        Stream preview,
        string previewContentType,
        CancellationToken cancellationToken = default)
    {
        var metadataError = ValidateMetadata(request);
        if (metadataError is not null)
            return (null, metadataError, false);

        if (!IsJsonContentType(layoutContentType))
            return (null, "Layout має бути JSON-файлом.", false);

        var layoutBytes = await ReadLimitedAsync(layout, MaxLayoutBytes, cancellationToken);
        if (layoutBytes is null)
            return (null, "Layout перевищує ліміт 1 МБ.", false);

        var layoutError = ValidateLayout(layoutBytes);
        if (layoutError is not null)
            return (null, layoutError, false);

        var previewBytes = await ReadLimitedAsync(preview, MaxPreviewBytes, cancellationToken);
        if (previewBytes is null)
            return (null, "Preview перевищує ліміт 5 МБ.", false);

        var previewExtension = GetPreviewExtension(previewBytes, previewContentType);
        if (previewExtension is null)
            return (null, "Preview має бути PNG, JPEG або WebP з коректними magic bytes.", false);

        var normalizedSlug = request.Slug!.Trim();
        if (await dbContext.ResumeTemplates.AnyAsync(t => t.Slug == normalizedSlug, cancellationToken))
            return (null, "Шаблон із таким slug уже існує.", true);

        var id = Guid.NewGuid();
        var layoutKey = $"templates/{id:N}/{Guid.NewGuid():N}/layout.json";
        var previewKey = $"templates/{id:N}/{Guid.NewGuid():N}/preview.{previewExtension}";
        var uploadedKeys = new List<string>();

        try
        {
            await using (var layoutStream = new MemoryStream(layoutBytes, writable: false))
            {
                await blobStorage.UploadAsync(layoutKey, layoutStream, "application/json", cancellationToken);
                uploadedKeys.Add(layoutKey);
            }

            await using (var previewStream = new MemoryStream(previewBytes, writable: false))
            {
                await blobStorage.UploadAsync(previewKey, previewStream, PreviewContentType(previewExtension), cancellationToken);
                uploadedKeys.Add(previewKey);
            }

            var now = timeProvider.GetUtcNow().UtcDateTime;
            var template = new ResumeTemplate
            {
                Id = id,
                Name = request.Name!.Trim(),
                Slug = normalizedSlug,
                Description = request.Description!.Trim(),
                Category = request.Category!.Trim(),
                PreviewImageUrl = $"/api/templates/{id}/preview",
                PreviewBlobKey = previewKey,
                LayoutBlobKey = layoutKey,
                StructureSchemaJson = Encoding.UTF8.GetString(layoutBytes),
                RendererKey = request.RendererKey!.Trim(),
                IsPremium = request.IsPremium,
                IsActive = true,
                IsPublished = false,
                CreatedAt = now,
                UpdatedAt = now
            };

            dbContext.ResumeTemplates.Add(template);
            await dbContext.SaveChangesAsync(cancellationToken);
            return (Map(template), null, false);
        }
        catch (DbUpdateException)
        {
            await CleanupAsync(uploadedKeys, cancellationToken);
            return (null, "Шаблон із таким slug уже існує.", true);
        }
        catch
        {
            await CleanupAsync(uploadedKeys, cancellationToken);
            throw;
        }
    }

    public async Task<(AdminTemplateResponse? Response, string? Error, bool Conflict)> UpdateAsync(
        Guid id,
        UpdateAdminTemplateRequest request,
        CancellationToken cancellationToken = default)
    {
        var template = await dbContext.ResumeTemplates.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (template is null)
            return (null, null, false);

        if (string.IsNullOrWhiteSpace(request.RowVersion))
            return (null, "Для оновлення потрібен rowVersion.", true);

        byte[] rowVersion;
        try
        {
            rowVersion = Convert.FromBase64String(request.RowVersion);
        }
        catch (FormatException)
        {
            return (null, "Некоректний rowVersion.", true);
        }

        var metadataError = ValidateMetadata(
            new CreateAdminTemplateRequest(
                request.Name,
                template.Slug,
                request.Description,
                request.Category,
                request.IsPremium,
                request.RendererKey));
        if (metadataError is not null)
            return (null, metadataError, false);

        if (request.IsPublished &&
            (!request.IsActive || !IsRendererReady(request.RendererKey) ||
             string.IsNullOrWhiteSpace(template.StructureSchemaJson) ||
             string.IsNullOrWhiteSpace(template.PreviewImageUrl)))
        {
            return (null, "TEMPLATE_NOT_READY", true);
        }

        dbContext.Entry(template).Property(t => t.RowVersion).OriginalValue = rowVersion;
        template.Name = request.Name!.Trim();
        template.Description = request.Description!.Trim();
        template.Category = request.Category!.Trim();
        template.RendererKey = request.RendererKey!.Trim();
        template.IsPremium = request.IsPremium;
        template.IsActive = request.IsActive;
        template.IsPublished = request.IsPublished;
        template.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return (Map(template), null, false);
        }
        catch (DbUpdateConcurrencyException)
        {
            dbContext.Entry(template).State = EntityState.Detached;
            return (null, "Шаблон уже змінено іншим користувачем.", true);
        }
    }

    public async Task<AdminTemplateResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var template = await dbContext.ResumeTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        return template is null ? null : Map(template);
    }

    public Task<string?> GetLayoutBlobKeyAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.ResumeTemplates
            .AsNoTracking()
            .Where(t => t.Id == id && t.LayoutBlobKey != "")
            .Select(t => t.LayoutBlobKey)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<AdminTemplateListResponse> GetPageAsync(
        int page,
        int pageSize,
        bool? isPublished,
        string? category,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = dbContext.ResumeTemplates.AsNoTracking();

        if (isPublished.HasValue)
            query = query.Where(t => t.IsPublished == isPublished.Value);
        if (!string.IsNullOrWhiteSpace(category))
            query = query.Where(t => t.Category == category.Trim());

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(t => t.UpdatedAt)
            .ThenBy(t => t.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new AdminTemplateListItemResponse(
                t.Id,
                t.Name,
                t.Slug,
                t.Category,
                t.IsPremium,
                t.IsActive,
                t.IsPublished,
                t.RendererKey,
                SupportedRenderers.Contains(t.RendererKey),
                t.PreviewImageUrl,
                t.UpdatedAt,
                Convert.ToBase64String(t.RowVersion ?? Array.Empty<byte>())))
            .ToListAsync(cancellationToken);

        return new AdminTemplateListResponse(items, totalCount, page, pageSize);
    }

    public async Task<(bool Found, bool InUse, string? Error)> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var template = await dbContext.ResumeTemplates.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (template is null)
            return (false, false, null);

        var inUse = await dbContext.Resumes.AnyAsync(r => r.TemplateId == id, cancellationToken) ||
                    await dbContext.ResumeVersions.AnyAsync(v => v.TemplateId == id, cancellationToken) ||
                    await dbContext.GuestResumeDrafts.AnyAsync(d => d.TemplateId == id, cancellationToken);
        if (inUse)
            return (true, true, "TEMPLATE_IN_USE");

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        dbContext.ResumeTemplates.Remove(template);
        dbContext.TemplateBlobCleanupOutbox.Add(new TemplateBlobCleanupOutboxItem
        {
            Id = Guid.NewGuid(),
            TemplateId = template.Id,
            LayoutBlobKey = template.LayoutBlobKey,
            PreviewBlobKey = template.PreviewBlobKey,
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (true, false, null);
    }

    private static string? ValidateMetadata(CreateAdminTemplateRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 100)
            return "Name є обов'язковим і має містити до 100 символів.";
        if (string.IsNullOrWhiteSpace(request.Slug) || request.Slug.Trim().Length > 150 || !SlugPattern.IsMatch(request.Slug.Trim()))
            return "Slug має містити лише lowercase-символи, цифри та дефіси.";
        if (string.IsNullOrWhiteSpace(request.Description) || request.Description.Trim().Length > 2000)
            return "Description є обов'язковим і має містити до 2000 символів.";
        if (string.IsNullOrWhiteSpace(request.Category) || request.Category.Trim().Length > 64)
            return "Category є обов'язковою і має містити до 64 символів.";
        if (string.IsNullOrWhiteSpace(request.RendererKey) || request.RendererKey.Trim().Length > 100)
            return "RendererKey є обов'язковим і має містити до 100 символів.";
        return null;
    }

    private static string? ValidateLayout(byte[] bytes)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return "Layout має бути JSON-об'єктом.";

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!AllowedLayoutKeys.Contains(property.Name))
                    return $"Layout містить недозволений ключ: {property.Name}.";
            }

            if (document.RootElement.TryGetProperty("schemaVersion", out var version) &&
                version.ValueKind is not (JsonValueKind.String or JsonValueKind.Number))
                return "schemaVersion має бути рядком або числом.";

            return null;
        }
        catch (JsonException)
        {
            return "Layout містить некоректний JSON.";
        }
    }

    private static bool IsRendererReady(string? rendererKey) =>
        rendererKey is not null && SupportedRenderers.Contains(rendererKey.Trim());

    private static bool IsJsonContentType(string contentType) =>
        contentType.Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
        contentType.Equals("text/json", StringComparison.OrdinalIgnoreCase);

    private static async Task<byte[]?> ReadLimitedAsync(Stream stream, int maxBytes, CancellationToken cancellationToken)
    {
        await using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        var total = 0;
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            total += read;
            if (total > maxBytes)
                return null;
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }
        return buffer.ToArray();
    }

    private static string? GetPreviewExtension(byte[] bytes, string contentType)
    {
        if (bytes.Length >= 8 && bytes.Take(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
            contentType.Equals("image/png", StringComparison.OrdinalIgnoreCase))
            return "png";
        if (bytes.Length >= 3 && bytes.Take(3).SequenceEqual(new byte[] { 255, 216, 255 }) &&
            contentType.Equals("image/jpeg", StringComparison.OrdinalIgnoreCase))
            return "jpg";
        if (bytes.Length >= 12 && Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF" &&
            Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP" &&
            contentType.Equals("image/webp", StringComparison.OrdinalIgnoreCase))
            return "webp";
        return null;
    }

    private static string PreviewContentType(string extension) => extension switch
    {
        "png" => "image/png",
        "jpg" => "image/jpeg",
        _ => "image/webp"
    };

    private async Task CleanupAsync(IEnumerable<string> keys, CancellationToken cancellationToken)
    {
        foreach (var key in keys.Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.OrdinalIgnoreCase))
            await blobStorage.DeleteAsync(key, cancellationToken);
    }

    private static AdminTemplateResponse Map(ResumeTemplate template) =>
        new(
            template.Id,
            template.Name,
            template.Slug,
            template.Description,
            template.Category,
            template.IsPremium,
            template.IsActive,
            template.IsPublished,
            template.RendererKey,
            IsRendererReady(template.RendererKey),
            string.IsNullOrWhiteSpace(template.LayoutBlobKey) ? null : $"/api/admin/templates/{template.Id}/layout",
            template.PreviewImageUrl,
            template.StructureSchemaJson,
            template.CreatedAt,
            template.UpdatedAt,
            Convert.ToBase64String(template.RowVersion ?? Array.Empty<byte>()));
}
