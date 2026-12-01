using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Response;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ResumeMaker.Infrastructure.Services;

public sealed class ResumeService(AppDbContext dbContext, IPhotoCleanupService photoCleanupService) : IResumeService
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
            .Where(r => r.Id == resumeId && r.UserId == userId)
            .Select(r => new
            {
                r.Id,
                r.Title,
                r.TemplateId,
                r.Status,
                r.ContentJson,
                r.UpdatedAt
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (resume is null)
        {
            return null;
        }

        return new ResumeDetailsResponse
        {
            Id = resume.Id,
            Title = resume.Title,
            TemplateId = resume.TemplateId,
            Status = resume.Status,
            Content = ParseJsonOrEmpty(resume.ContentJson),
            UpdatedAt = resume.UpdatedAt
        };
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

        var templateExists = await dbContext.ResumeTemplates
            .AsNoTracking()
            .AnyAsync(t => t.Id == request.TemplateId && t.IsActive, cancellationToken);

        if (!templateExists)
        {
            throw new ArgumentException("Обраний шаблон не знайдено або він недоступний.");
        }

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
                CreatedAt = now
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return new ResumeDetailsResponse
        {
            Id = resume.Id,
            Title = resume.Title,
            TemplateId = resume.TemplateId,
            Status = resume.Status,
            Content = ParseJsonOrEmpty(resume.ContentJson),
            UpdatedAt = resume.UpdatedAt,
            SavedVersionNumber = savedVersionNumber
        };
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

        var photoKeys = new HashSet<string>(StringComparer.Ordinal);
        CollectPhotoKeys(resume.ContentJson, photoKeys);
        foreach (var version in versions)
        {
            CollectPhotoKeys(version.ContentJson, photoKeys);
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
}