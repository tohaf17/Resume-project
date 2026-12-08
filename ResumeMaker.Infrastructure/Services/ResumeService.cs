using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Response;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ResumeMaker.Infrastructure.Services;

public sealed class ResumeService(
    AppDbContext dbContext,
    IPhotoCleanupService photoCleanupService,
    IBlobStorageService blobStorageService,
    IEntitlementService? entitlementService = null) : IResumeService
{
    public async Task<CreateResumeResponse> CreateAsync(
        Guid userId,
        CreateResumeRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            throw new ArgumentException("Назва резюме (title) не може бути порожньою.");
        }

        var trimmedTitle = request.Title.Trim();
        if (trimmedTitle.Length > 200)
        {
            throw new ArgumentException("Назва резюме не може перевищувати 200 символів.");
        }

        if (request.TemplateId == Guid.Empty)
        {
            throw new ArgumentException("Некоректний ідентифікатор шаблону.");
        }

        var template = await dbContext.ResumeTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId, cancellationToken);

        if (template is null || !template.IsActive)
        {
            throw new ArgumentException("Обраний шаблон не знайдено або він недоступний.");
        }

        await EnsurePremiumTemplateAccessAsync(userId, template.IsPremium, cancellationToken);

        var now = DateTime.UtcNow;

        var resume = new Resume
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TemplateId = template.Id,
            Title = trimmedTitle,
            Status = "Draft",
            ContentJson = "{}",
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.Resumes.Add(resume);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new CreateResumeResponse
        {
            Id = resume.Id,
            Title = resume.Title,
            TemplateId = resume.TemplateId,
            Status = resume.Status,
            CreatedAt = resume.CreatedAt
        };
    }

    public async Task<IReadOnlyList<ResumeListItemResponse>> GetUserResumesAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Resumes
            .AsNoTracking()
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.UpdatedAt)
            .Select(r => new ResumeListItemResponse
            {
                Id = r.Id,
                Title = r.Title,
                Status = r.Status,
                UpdatedAt = r.UpdatedAt
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<ResumeDetailsResponse?> GetByIdAsync(
        Guid userId,
        Guid resumeId,
        CancellationToken cancellationToken = default)
    {
        var resume = await dbContext.Resumes
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);

        return resume is null ? null : MapToDetailsResponse(resume);
    }

    public async Task<ResumeDetailsResponse?> UpdateAsync(
        Guid userId,
        Guid resumeId,
        UpdateResumeRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            throw new ArgumentException("Назва резюме (title) не може бути порожньою.");
        }

        var trimmedTitle = request.Title.Trim();
        if (trimmedTitle.Length > 200)
        {
            throw new ArgumentException("Назва резюме не може перевищувати 200 символів.");
        }

        if (request.TemplateId == Guid.Empty)
        {
            throw new ArgumentException("Некоректний ідентифікатор шаблону.");
        }

        if (request.Content.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Поле content має бути валідним JSON-об'єктом.");
        }

        var template = await dbContext.ResumeTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId && t.IsActive, cancellationToken);

        if (template is null)
        {
            throw new ArgumentException("Обраний шаблон не знайдено або він недоступний.");
        }

        await EnsurePremiumTemplateAccessAsync(userId, template.IsPremium, cancellationToken);

        var resume = await dbContext.Resumes
            .FirstOrDefaultAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);

        if (resume is null)
        {
            return null;
        }

        if (request.ExpectedUpdatedAt.HasValue)
        {
            var expectedUtc = request.ExpectedUpdatedAt.Value.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(request.ExpectedUpdatedAt.Value, DateTimeKind.Utc)
                : request.ExpectedUpdatedAt.Value.ToUniversalTime();

            if (resume.UpdatedAt > expectedUtc.AddTicks(10))
            {
                throw new DbUpdateConcurrencyException(
                    "Резюме вже було змінено новішим записом. Оновіть дані перед збереженням.");
            }
        }

        var now = DateTime.UtcNow;
        var rawContent = request.Content.GetRawText();

        resume.Title = trimmedTitle;
        resume.TemplateId = request.TemplateId;
        resume.ContentJson = rawContent;
        resume.UpdatedAt = now;

        int? savedVersionNumber = null;
        if (request.SaveVersion)
        {
            var currentMaxVersion = await dbContext.ResumeVersions
                .Where(v => v.ResumeId == resume.Id)
                .Select(v => (int?)v.VersionNumber)
                .MaxAsync(cancellationToken) ?? 0;

            savedVersionNumber = currentMaxVersion + 1;

            dbContext.ResumeVersions.Add(new ResumeVersion
            {
                Id = Guid.NewGuid(),
                ResumeId = resume.Id,
                VersionNumber = savedVersionNumber.Value,
                TemplateId = resume.TemplateId,
                Title = resume.Title,
                ContentJson = resume.ContentJson,
                PhotoId = resume.CurrentPhotoId,
                ColorScheme = resume.ColorScheme,
                FontFamily = resume.FontFamily,
                Language = resume.Language,
                BlocksOrder = resume.BlocksOrder,
                CreatedAt = now
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return MapToDetailsResponse(resume, savedVersionNumber);
    }

    public async Task<bool> AutosaveAsync(
        Guid userId,
        Guid resumeId,
        AutosaveResumeRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || request.Content.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Поле content має бути валідним JSON-об'єктом.");
        }

        var resume = await dbContext.Resumes
            .FirstOrDefaultAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);

        if (resume is null)
        {
            return false;
        }

        resume.ContentJson = MergeContentJson(resume.ContentJson, request.Content);
        resume.UpdatedAt = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static string MergeContentJson(string? existingJson, JsonElement patchContent)
    {
        var baseRaw = string.IsNullOrWhiteSpace(existingJson) ? "{}" : existingJson;
        var rootNode = JsonNode.Parse(baseRaw) as JsonObject ?? new JsonObject();
        var patchNode = JsonNode.Parse(patchContent.GetRawText()) as JsonObject;

        if (patchNode is not null)
        {
            MergeJsonObjects(rootNode, patchNode);
        }

        return rootNode.ToJsonString();
    }

    private static void MergeJsonObjects(JsonObject target, JsonObject patch)
    {
        foreach (var (key, patchValue) in patch)
        {
            if (patchValue is JsonObject patchObj && target[key] is JsonObject targetObj)
            {
                MergeJsonObjects(targetObj, patchObj);
            }
            else
            {
                target[key] = patchValue?.DeepClone();
            }
        }
    }

    public async Task<bool> DeleteAsync(
        Guid userId,
        Guid resumeId,
        CancellationToken cancellationToken = default)
    {
        var resume = await dbContext.Resumes
            .FirstOrDefaultAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);

        if (resume is null)
        {
            return false;
        }

        var versions = await dbContext.ResumeVersions
            .Where(v => v.ResumeId == resume.Id)
            .ToListAsync(cancellationToken);

        var resumePhotos = await dbContext.ResumePhotos
            .Where(p => p.ResumeId == resume.Id)
            .ToListAsync(cancellationToken);

        var photoKeys = new HashSet<string>(StringComparer.Ordinal);
        CollectPhotoKeys(resume.ContentJson, photoKeys);
        foreach (var version in versions)
        {
            CollectPhotoKeys(version.ContentJson, photoKeys);
        }

        foreach (var photo in resumePhotos)
        {
            if (!string.IsNullOrWhiteSpace(photo.BlobKey))
            {
                photoKeys.Add(photo.BlobKey);
            }
        }

        await photoCleanupService.EnqueueForDeletionAsync(resume.Id, photoKeys, cancellationToken);

        if (versions.Count > 0)
        {
            dbContext.ResumeVersions.RemoveRange(versions);
        }

        dbContext.Resumes.Remove(resume);
        await dbContext.SaveChangesAsync(cancellationToken);

        return true;
    }

    private static void CollectPhotoKeys(string? json, HashSet<string> keys)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            ExtractPhotoKeysFromElement(doc.RootElement, keys);
        }
        catch (JsonException)
        {
            // Ігноруємо невалідний JSON під час очищення
        }
    }

    private static void ExtractPhotoKeysFromElement(JsonElement element, HashSet<string> keys)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    var name = property.Name;

                    if (name.Equals("photoKey", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("avatarKey", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("imageKey", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("fileKey", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("storageKey", StringComparison.OrdinalIgnoreCase))
                    {
                        if (property.Value.ValueKind == JsonValueKind.String)
                        {
                            var val = property.Value.GetString();
                            if (!string.IsNullOrWhiteSpace(val))
                            {
                                keys.Add(val.Trim());
                            }
                        }
                    }
                    else if (name.Equals("photo", StringComparison.OrdinalIgnoreCase) ||
                             name.Equals("avatar", StringComparison.OrdinalIgnoreCase) ||
                             name.Equals("image", StringComparison.OrdinalIgnoreCase))
                    {
                        if (property.Value.ValueKind == JsonValueKind.String)
                        {
                            var val = property.Value.GetString();
                            if (!string.IsNullOrWhiteSpace(val) &&
                                !val.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                            {
                                keys.Add(val.Trim());
                            }
                        }
                        else if (property.Value.ValueKind == JsonValueKind.Object)
                        {
                            if (property.Value.TryGetProperty("key", out var keyProp) &&
                                keyProp.ValueKind == JsonValueKind.String)
                            {
                                var val = keyProp.GetString();
                                if (!string.IsNullOrWhiteSpace(val))
                                {
                                    keys.Add(val.Trim());
                                }
                            }
                        }
                    }

                    ExtractPhotoKeysFromElement(property.Value, keys);
                }
                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    ExtractPhotoKeysFromElement(item, keys);
                }
                break;
        }
    }

    private static JsonElement ParseJsonOrEmpty(string? json)
    {
        var raw = string.IsNullOrWhiteSpace(json) ? "{}" : json;
        using var doc = JsonDocument.Parse(raw);
        return doc.RootElement.Clone();
    }

    public async Task<UploadResumePhotoResponse?> UploadPhotoAsync(
        Guid userId,
        Guid resumeId,
        Stream fileStream,
        string contentType,
        long fileSizeBytes,
        PhotoCroppingDto cropping,
        CancellationToken cancellationToken = default)
    {
        var (normalizedType, imgWidth, imgHeight) =
            await ImageValidator.ValidateAndReadDimensionsAsync(fileStream, fileSizeBytes, cancellationToken);

        if (!double.IsFinite(cropping.X) || !double.IsFinite(cropping.Y) ||
            !double.IsFinite(cropping.Width) || !double.IsFinite(cropping.Height) ||
            !double.IsFinite(cropping.Zoom) ||
            cropping.Zoom <= 0 || cropping.Zoom > 10)
        {
            throw new ArgumentException("Некоректні параметри масштабу або координат кадрування.");
        }

        if (cropping.Width <= 0 || cropping.Height <= 0 ||
            cropping.X < 0 || cropping.Y < 0 ||
            cropping.X + cropping.Width > imgWidth ||
            cropping.Y + cropping.Height > imgHeight)
        {
            throw new ArgumentException(
                $"Координати кадрування виходять за межі зображення ({imgWidth}x{imgHeight} px).");
        }

        var resume = await dbContext.Resumes
            .FirstOrDefaultAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);

        if (resume is null)
            return null;

        var photoId = Guid.NewGuid();
        var extension = normalizedType == "image/png" ? "png" : "jpg";
        var blobKey = $"resumes/{resume.Id}/photos/{photoId}.{extension}";

        await blobStorageService.UploadAsync(blobKey, fileStream, normalizedType, cancellationToken);

        var existingPhotos = await dbContext.ResumePhotos
            .Where(p => p.ResumeId == resume.Id)
            .ToListAsync(cancellationToken);

        var referencedPhotoIds = await dbContext.ResumeVersions
            .Where(v => v.ResumeId == resume.Id && v.PhotoId != null)
            .Select(v => v.PhotoId!.Value)
            .ToListAsync(cancellationToken);

        var keysToDelete = new List<string>();
        foreach (var prev in existingPhotos)
        {
            prev.IsCurrent = false;
            if (!referencedPhotoIds.Contains(prev.Id))
            {
                keysToDelete.Add(prev.BlobKey);
                dbContext.ResumePhotos.Remove(prev);
            }
        }

        if (keysToDelete.Count > 0)
        {
            await photoCleanupService.EnqueueForDeletionAsync(resume.Id, keysToDelete, cancellationToken);
        }

        var now = DateTime.UtcNow;
        var newPhoto = new ResumePhoto
        {
            Id = photoId,
            ResumeId = resume.Id,
            BlobKey = blobKey,
            ContentType = normalizedType,
            FileSizeBytes = fileSizeBytes,
            ImageWidth = imgWidth,
            ImageHeight = imgHeight,
            CropX = cropping.X,
            CropY = cropping.Y,
            CropWidth = cropping.Width,
            CropHeight = cropping.Height,
            Zoom = cropping.Zoom,
            IsCurrent = true,
            CreatedAt = now
        };

        dbContext.ResumePhotos.Add(newPhoto);
        resume.CurrentPhotoId = newPhoto.Id;
        resume.UpdatedAt = now;

        await dbContext.SaveChangesAsync(cancellationToken);

        return new UploadResumePhotoResponse
        {
            PhotoId = newPhoto.Id,
            BlobUrl = blobStorageService.GenerateSignedReadUrl(newPhoto.BlobKey, TimeSpan.FromHours(1)),
            Cropping = cropping
        };
    }

    public async Task<IReadOnlyList<ResumeVersionItemResponse>?> GetVersionsAsync(
        Guid userId,
        Guid resumeId,
        CancellationToken cancellationToken = default)
    {
        var exists = await dbContext.Resumes
            .AsNoTracking()
            .AnyAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);

        if (!exists)
            return null;

        return await dbContext.ResumeVersions
            .AsNoTracking()
            .Where(v => v.ResumeId == resumeId)
            .OrderByDescending(v => v.VersionNumber)
            .Select(v => new ResumeVersionItemResponse
            {
                VersionNumber = v.VersionNumber,
                CreatedAt = v.CreatedAt
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<ResumeDetailsResponse?> RestoreVersionAsync(
        Guid userId,
        Guid resumeId,
        int versionNumber,
        CancellationToken cancellationToken = default)
    {
        var resume = await dbContext.Resumes
            .FirstOrDefaultAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);

        if (resume is null)
            return null;

        var version = await dbContext.ResumeVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.ResumeId == resumeId && v.VersionNumber == versionNumber, cancellationToken);

        if (version is null)
            return null;

        resume.Title = version.Title;
        resume.TemplateId = version.TemplateId;
        resume.ContentJson = version.ContentJson;
        resume.CurrentPhotoId = version.PhotoId;
        resume.ColorScheme = version.ColorScheme;
        resume.FontFamily = version.FontFamily;
        resume.Language = version.Language;
        resume.BlocksOrder = version.BlocksOrder;
        resume.UpdatedAt = DateTime.UtcNow;

        var photos = await dbContext.ResumePhotos
            .Where(p => p.ResumeId == resume.Id)
            .ToListAsync(cancellationToken);

        foreach (var photo in photos)
        {
            photo.IsCurrent = version.PhotoId.HasValue && photo.Id == version.PhotoId.Value;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return MapToDetailsResponse(resume);
    }

    public async Task<PublishResumeResponse?> PublishAsync(
        Guid userId,
        Guid resumeId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var resume = await dbContext.Resumes
            .FirstOrDefaultAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);

        if (resume is null)
            return null;

        var now = DateTime.UtcNow;

        if (string.IsNullOrWhiteSpace(resume.PublicSlug))
        {
            resume.PublicSlug = await GenerateUniqueSlugAsync(cancellationToken);
        }

        var currentMaxVersion = await dbContext.ResumeVersions
            .Where(v => v.ResumeId == resume.Id)
            .Select(v => (int?)v.VersionNumber)
            .MaxAsync(cancellationToken) ?? 0;

        var nextVersionNumber = currentMaxVersion + 1;

        var publishedSnapshot = new ResumeVersion
        {
            Id = Guid.NewGuid(),
            ResumeId = resume.Id,
            VersionNumber = nextVersionNumber,
            TemplateId = resume.TemplateId,
            Title = resume.Title,
            ContentJson = resume.ContentJson,
            PhotoId = resume.CurrentPhotoId,
            ColorScheme = resume.ColorScheme,
            FontFamily = resume.FontFamily,
            Language = resume.Language,
            BlocksOrder = resume.BlocksOrder,
            CreatedAt = now
        };

        dbContext.ResumeVersions.Add(publishedSnapshot);

        resume.PublishedVersionId = publishedSnapshot.Id;
        resume.Status = "Published";
        resume.UpdatedAt = now;

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new PublishResumeResponse
        {
            Slug = resume.PublicSlug,
            PublicUrl = $"/r/{resume.PublicSlug}",
            Status = resume.Status,
            PublishedVersionNumber = nextVersionNumber
        };
    }

    public async Task<PublicResumeResponse?> GetPublicBySlugAsync(
        string slug,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return null;

        var normalizedSlug = slug.Trim();

        var publishedData = await (
            from r in dbContext.Resumes.AsNoTracking()
            join v in dbContext.ResumeVersions.AsNoTracking() on r.PublishedVersionId equals v.Id
            where r.PublicSlug == normalizedSlug && r.Status == "Published"
            select new
            {
                r.PublicSlug,
                v.Title,
                v.TemplateId,
                v.ContentJson,
                v.ColorScheme,
                v.FontFamily,
                v.Language,
                v.BlocksOrder,
                v.PhotoId,
                v.CreatedAt
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (publishedData is null)
            return null;

        string? photoUrl = null;
        if (publishedData.PhotoId.HasValue)
        {
            var blobKey = await dbContext.ResumePhotos
                .AsNoTracking()
                .Where(p => p.Id == publishedData.PhotoId.Value)
                .Select(p => p.BlobKey)
                .FirstOrDefaultAsync(cancellationToken);

            if (!string.IsNullOrWhiteSpace(blobKey))
            {
                photoUrl = blobStorageService.GenerateSignedReadUrl(blobKey, TimeSpan.FromHours(1));
            }
        }

        return new PublicResumeResponse
        {
            Slug = publishedData.PublicSlug!,
            Title = publishedData.Title,
            TemplateId = publishedData.TemplateId,
            Content = ParseJsonOrEmpty(publishedData.ContentJson),
            ColorScheme = publishedData.ColorScheme,
            FontFamily = publishedData.FontFamily,
            Language = publishedData.Language,
            BlocksOrder = publishedData.BlocksOrder,
            PhotoUrl = photoUrl,
            PublishedAt = publishedData.CreatedAt
        };
    }

    private async Task<string> GenerateUniqueSlugAsync(CancellationToken cancellationToken)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(18);
            var slug = Convert.ToBase64String(bytes)
                .Replace('+', '-')
                .Replace('/', '_')
                .TrimEnd('=');

            var exists = await dbContext.Resumes
                .AsNoTracking()
                .AnyAsync(r => r.PublicSlug == slug, cancellationToken);

            if (!exists)
                return slug;
        }

        throw new InvalidOperationException("Не вдалося згенерувати унікальний публічний slug.");
    }

    public async Task<ResumeDetailsResponse?> UpdateColorAsync(
    Guid userId,
    Guid resumeId,
    UpdateResumeColorRequest request,
    CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            throw new ArgumentException("Тіло запиту не може бути порожнім.");
        }

        var resume = await dbContext.Resumes
            .FirstOrDefaultAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);

        if (resume is null)
        {
            return null;
        }

        var schemaJson = await dbContext.ResumeTemplates
            .AsNoTracking()
            .Where(t => t.Id == resume.TemplateId)
            .Select(t => t.StructureSchemaJson)
            .FirstOrDefaultAsync(cancellationToken);

        var normalizedColor = ResumeCustomizationValidator.ValidateAndNormalizeColor(
            request.ColorScheme,
            schemaJson);

        if (ResumeCustomizationValidator.IsPremiumColor(normalizedColor))
        {
            await EnsureCustomizationAccessAsync(userId, cancellationToken);
        }

        resume.ColorScheme = normalizedColor;
        resume.UpdatedAt = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);

        return MapToDetailsResponse(resume);
    }

    public async Task<ResumeDetailsResponse?> UpdateFontAsync(
        Guid userId,
        Guid resumeId,
        UpdateResumeFontRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            throw new ArgumentException("Тіло запиту не може бути порожнім.");
        }

        var resume = await dbContext.Resumes
            .FirstOrDefaultAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);

        if (resume is null)
        {
            return null;
        }

        var schemaJson = await dbContext.ResumeTemplates
            .AsNoTracking()
            .Where(t => t.Id == resume.TemplateId)
            .Select(t => t.StructureSchemaJson)
            .FirstOrDefaultAsync(cancellationToken);

        var normalizedFont = ResumeCustomizationValidator.ValidateAndNormalizeFont(
            request.FontFamily,
            schemaJson);

        if (ResumeCustomizationValidator.IsPremiumFont(normalizedFont))
        {
            await EnsureCustomizationAccessAsync(userId, cancellationToken);
        }

        resume.FontFamily = normalizedFont;
        resume.UpdatedAt = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);

        return MapToDetailsResponse(resume);
    }

    public async Task<ResumeDetailsResponse?> UpdateBlocksOrderAsync(
    Guid userId,
    Guid resumeId,
    UpdateResumeBlocksOrderRequest request,
    CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            throw new ArgumentException("Тіло запиту не може бути порожнім.");
        }

        var resume = await dbContext.Resumes
            .FirstOrDefaultAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);

        if (resume is null)
        {
            return null;
        }

        var schemaJson = await dbContext.ResumeTemplates
            .AsNoTracking()
            .Where(t => t.Id == resume.TemplateId)
            .Select(t => t.StructureSchemaJson)
            .FirstOrDefaultAsync(cancellationToken);

        var normalizedBlocks = ResumeCustomizationValidator.ValidateAndNormalizeBlocksOrder(
            request.BlocksOrder,
            schemaJson);

        resume.BlocksOrder = JsonSerializer.Serialize(normalizedBlocks);
        resume.UpdatedAt = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);

        return MapToDetailsResponse(resume);
    }

    private static ResumeDetailsResponse MapToDetailsResponse(Resume resume, int? savedVersionNumber = null)
    {
        return new ResumeDetailsResponse
        {
            Id = resume.Id,
            Title = resume.Title,
            TemplateId = resume.TemplateId,
            Status = resume.Status,
            Content = ParseJsonOrEmpty(resume.ContentJson),
            ColorScheme = resume.ColorScheme,
            FontFamily = resume.FontFamily,
            Language = resume.Language,
            BlocksOrder = ParseBlocksOrder(resume.BlocksOrder),
            UpdatedAt = resume.UpdatedAt,
            SavedVersionNumber = savedVersionNumber
        };
    }

    private async Task EnsurePremiumTemplateAccessAsync(Guid userId, bool isPremium, CancellationToken cancellationToken)
    {
        if (isPremium && entitlementService is not null &&
            !await entitlementService.HasFeatureAsync(userId, "PREMIUM_TEMPLATE", cancellationToken))
            throw new FeatureNotAvailableException("PREMIUM_TEMPLATE");
    }

    private async Task EnsureCustomizationAccessAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (entitlementService is not null &&
            !await entitlementService.HasFeatureAsync(userId, "COLOR_CUSTOMIZATION", cancellationToken))
            throw new FeatureNotAvailableException("COLOR_CUSTOMIZATION");
    }

    private static IReadOnlyList<string>? ParseBlocksOrder(string? rawBlocksOrder)
    {
        if (string.IsNullOrWhiteSpace(rawBlocksOrder))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(rawBlocksOrder);
        }
        catch (JsonException)
        {
            return rawBlocksOrder
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
        }
    }

    public async Task<ResumeDetailsResponse?> UpdateLanguageAsync(
        Guid userId,
        Guid resumeId,
        UpdateResumeLanguageRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            throw new ArgumentException("Тіло запиту не може бути порожнім.");
        }

        var resume = await dbContext.Resumes
            .FirstOrDefaultAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);

        if (resume is null)
        {
            return null;
        }

        var schemaJson = await dbContext.ResumeTemplates
            .AsNoTracking()
            .Where(t => t.Id == resume.TemplateId)
            .Select(t => t.StructureSchemaJson)
            .FirstOrDefaultAsync(cancellationToken);

        var normalizedLanguage = ResumeCustomizationValidator.ValidateAndNormalizeLanguage(
            request.Language,
            schemaJson);

        resume.Language = normalizedLanguage;
        resume.UpdatedAt = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);

        return MapToDetailsResponse(resume);
    }
}
