using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Response;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;
using System.Text.Json;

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

    private static JsonElement ParseJsonOrEmpty(string? json)
    {
        var raw = string.IsNullOrWhiteSpace(json) ? "{}" : json;
        using var doc = JsonDocument.Parse(raw);
        return doc.RootElement.Clone();
    }
}