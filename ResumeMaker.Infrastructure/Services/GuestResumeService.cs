using System;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.Services
{
    public class GuestResumeService : IGuestResumeService
    {
        private readonly AppDbContext _dbContext;
        private readonly ResumePdfRenderer _pdfRenderer;
        private readonly ILogger<GuestResumeService> _logger;
        private static readonly TimeSpan DraftLifetime = TimeSpan.FromDays(7);
        private const int MaxContentBytes = 64 * 1024; // Максимум 64 KB на JSON чернетки
        private const int MaxPdfBytes = 2 * 1024 * 1024;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public GuestResumeService(AppDbContext dbContext, ResumePdfRenderer pdfRenderer, ILogger<GuestResumeService> logger)
        {
            _dbContext = dbContext;
            _pdfRenderer = pdfRenderer;
            _logger = logger;
        }

        public async Task<ServiceResult<(CreateGuestResumeResponse Response, Guid GuestSessionId)>> CreateDraftAsync(
            CreateGuestResumeRequest request,
            Guid? existingGuestSessionId,
            CancellationToken cancellationToken = default)
        {
            var template = await _dbContext.ResumeTemplates
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == request.TemplateId && t.IsActive, cancellationToken);

            if (template is null)
            {
                return new ServiceResult<(CreateGuestResumeResponse, Guid)>(
                    default,
                    "Вказаний шаблон не знайдено або він недоступний.",
                    GuestResumeErrorType.BadRequest);
            }

            if (template.IsPremium)
            {
                return new ServiceResult<(CreateGuestResumeResponse, Guid)>(
                    default,
                    "Обраний шаблон доступний лише для авторизованих користувачів із підпискою.",
                    GuestResumeErrorType.BadRequest);
            }

            var guestSessionId = existingGuestSessionId.HasValue &&
                await _dbContext.GuestResumeDrafts.AnyAsync(d => d.GuestSessionId == existingGuestSessionId, cancellationToken)
                ? existingGuestSessionId.Value
                : Guid.NewGuid();
            var now = DateTime.UtcNow;
            var expiresAt = now.Add(DraftLifetime);

            var initialContent = new GuestResumeContentDto
            {
                PersonalInfo = new GuestPersonalInfoDto()
            };

            var draft = new GuestResumeDraft
            {
                Id = Guid.NewGuid(),
                TemplateId = template.Id,
                GuestSessionId = guestSessionId,
                ContentJson = JsonSerializer.Serialize(initialContent, JsonOptions),
                CreatedAt = now,
                UpdatedAt = now,
                ExpiresAt = expiresAt
            };

            _dbContext.GuestResumeDrafts.Add(draft);
            await _dbContext.SaveChangesAsync(cancellationToken);

            var response = new CreateGuestResumeResponse
            {
                Id = draft.Id,
                TemplateId = draft.TemplateId,
                ExpiresAt = DateTime.SpecifyKind(draft.ExpiresAt, DateTimeKind.Utc)
            };

            return new ServiceResult<(CreateGuestResumeResponse, Guid)>((response, guestSessionId), null);
        }

        public async Task<ServiceResult<GuestResumeDraftResponse>> UpdateDraftAsync(
            Guid draftId,
            Guid guestSessionId,
            UpdateGuestResumeRequest request,
            CancellationToken cancellationToken = default)
        {
            var serializedContent = JsonSerializer.Serialize(request.Content, JsonOptions);
            if (Encoding.UTF8.GetByteCount(serializedContent) > MaxContentBytes)
            {
                return new ServiceResult<GuestResumeDraftResponse>(
                    null,
                    $"Розмір даних чернетки перевищує максимально допустимий ліміт ({MaxContentBytes / 1024} KB).",
                    GuestResumeErrorType.BadRequest);
            }

            var draft = await _dbContext.GuestResumeDrafts
                .FirstOrDefaultAsync(d => d.Id == draftId && d.GuestSessionId == guestSessionId, cancellationToken);

            if (draft is null)
            {
                return new ServiceResult<GuestResumeDraftResponse>(
                    null,
                    "Чернетку не знайдено.",
                    GuestResumeErrorType.NotFound);
            }

            var now = DateTime.UtcNow;
            if (draft.IsExpired(now) || draft.ClaimedAt.HasValue)
            {
                return new ServiceResult<GuestResumeDraftResponse>(
                    null,
                    "Термін дії гостьової чернетки закінчився. Редагування недоступне.",
                    GuestResumeErrorType.Gone);
            }

            draft.ContentJson = serializedContent;
            draft.UpdatedAt = now;
            draft.Version = Guid.NewGuid();

            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return new(null, "Чернетку вже змінено або перенесено.", GuestResumeErrorType.Conflict);
            }

            var response = new GuestResumeDraftResponse
            {
                Id = draft.Id,
                TemplateId = draft.TemplateId,
                Content = request.Content,
                UpdatedAt = DateTime.SpecifyKind(draft.UpdatedAt, DateTimeKind.Utc),
                ExpiresAt = DateTime.SpecifyKind(draft.ExpiresAt, DateTimeKind.Utc)
            };

            return new ServiceResult<GuestResumeDraftResponse>(response, null);
        }

        public async Task<ServiceResult<byte[]>> ExportPdfAsync(
            Guid draftId, Guid guestSessionId, CancellationToken cancellationToken)
        {
            var draft = await _dbContext.GuestResumeDrafts.AsNoTracking()
                .SingleOrDefaultAsync(d => d.Id == draftId && d.GuestSessionId == guestSessionId, cancellationToken);
            if (draft is null)
                return new(null, "Чернетку не знайдено.", GuestResumeErrorType.NotFound);
            if (draft.IsExpired(DateTime.UtcNow) || draft.ClaimedAt.HasValue)
                return new(null, "Чернетка більше недоступна.", GuestResumeErrorType.Gone);
            if (Encoding.UTF8.GetByteCount(draft.ContentJson) > MaxContentBytes)
                return new(null, "Чернетка перевищує ліміт розміру.", GuestResumeErrorType.TooLarge);

            try
            {
                var content = JsonSerializer.Deserialize<GuestResumeContentDto>(draft.ContentJson, JsonOptions)
                    ?? throw new JsonException("Missing resume content.");
                cancellationToken.ThrowIfCancellationRequested();
                var pdf = _pdfRenderer.Render(content);
                if (pdf.Length > MaxPdfBytes)
                    return new(null, "PDF перевищує ліміт розміру.", GuestResumeErrorType.TooLarge);

                _logger.LogInformation("Exported guest resume draft {DraftId}", draftId);
                return new(pdf, null);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError("PDF export failed for draft {DraftId} ({ErrorType})", draftId, exception.GetType().Name);
                return new(null, "Не вдалося сформувати PDF.", GuestResumeErrorType.ExportFailed);
            }
        }

        public async Task<ServiceResult<ClaimDraftResponse>> ClaimDraftAsync(
            Guid draftId, Guid guestSessionId, Guid userId, CancellationToken cancellationToken)
        {
            if (!await _dbContext.Users.AnyAsync(u => u.Id == userId, cancellationToken))
                return new(null, "Акаунт не знайдено.", GuestResumeErrorType.Unauthorized);

            var draft = await _dbContext.GuestResumeDrafts
                .SingleOrDefaultAsync(d => d.Id == draftId && d.GuestSessionId == guestSessionId, cancellationToken);
            if (draft is null)
                return new(null, "Чернетку не знайдено.", GuestResumeErrorType.NotFound);
            if (draft.ClaimedAt.HasValue)
                return await GetPreviousClaimAsync(draftId, userId, cancellationToken);

            var now = DateTime.UtcNow;
            if (draft.IsExpired(now))
                return new(null, "Чернетка більше недоступна.", GuestResumeErrorType.Gone);

            // The stable ID enforces one permanent resume per draft at the database level.
            var resume = new Resume
            {
                Id = draft.Id,
                UserId = userId,
                TemplateId = draft.TemplateId,
                ContentJson = draft.ContentJson,
                CreatedAt = now
            };
            _dbContext.Resumes.Add(resume);
            draft.ClaimedAt = now;
            draft.Version = Guid.NewGuid();
            draft.ContentJson = "{}";

            try
            {
                // EF commits the insert and the concurrency-checked draft update together.
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return await GetPreviousClaimAsync(draftId, userId, cancellationToken);
            }
            catch (DbUpdateException)
            {
                if (await _dbContext.Resumes.AsNoTracking().AnyAsync(r => r.Id == draftId, cancellationToken))
                    return await GetPreviousClaimAsync(draftId, userId, cancellationToken);
                throw;
            }

            _logger.LogInformation("Claimed guest resume draft {DraftId}", draftId);
            return new(new ClaimDraftResponse(resume.Id, true), null);
        }

        private async Task<ServiceResult<ClaimDraftResponse>> GetPreviousClaimAsync(
            Guid draftId, Guid userId, CancellationToken cancellationToken)
        {
            var ownerId = await _dbContext.Resumes.AsNoTracking()
                .Where(r => r.Id == draftId)
                .Select(r => (Guid?)r.UserId)
                .SingleOrDefaultAsync(cancellationToken);

            return ownerId == userId
                ? new(new ClaimDraftResponse(draftId, true), null)
                : new(null, "Чернетку вже перенесено або змінено.", GuestResumeErrorType.Conflict);
        }
    }
}
