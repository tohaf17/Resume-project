using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Response;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ResumeMaker.Infrastructure.Services;

public sealed class ResumeService(AppDbContext dbContext) : IResumeService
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

    private static JsonElement ParseJsonOrEmpty(string? json)
    {
        var raw = string.IsNullOrWhiteSpace(json) ? "{}" : json;
        using var doc = JsonDocument.Parse(raw);
        return doc.RootElement.Clone();
    }
}