using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ResumeMaker.Application.DTOs.Export;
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
        private readonly IEnumerable<IResumeDocumentGenerator> _documentGenerators;
        private readonly ILogger<GuestResumeService> _logger;
        private static readonly TimeSpan DraftLifetime = TimeSpan.FromHours(24);
        private const int MaxContentBytes = 64 * 1024;
        private const int MaxPhotoBytes = 3 * 1024 * 1024;
        private const int MaxPdfBytes = 10 * 1024 * 1024;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public GuestResumeService(
            AppDbContext dbContext,
            IEnumerable<IResumeDocumentGenerator> documentGenerators,
            ILogger<GuestResumeService> logger)
        {
            _dbContext = dbContext;
            _documentGenerators = documentGenerators;
            _logger = logger;
        }

        public async Task<ServiceResult<(CreateGuestResumeResponse Response, Guid GuestSessionId)>> CreateDraftAsync(
            CreateGuestResumeRequest request,
            Guid? existingGuestSessionId,
            CancellationToken cancellationToken = default)
        {
            var template = await _dbContext.ResumeTemplates
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == request.TemplateId && t.IsActive && t.IsPublished, cancellationToken);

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
                    "Чернетка більше недоступна для редагування.",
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
            Guid draftId,
            Guid guestSessionId,
            ExportGuestPdfRequest? request = null,
            CancellationToken cancellationToken = default)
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
                var pdfGenerator = _documentGenerators.FirstOrDefault(g => g.Format == ExportFormat.Pdf)
                    ?? throw new InvalidOperationException("PDF document generator is not registered.");

                var snapshot = new ExportSnapshot
                {
                    TemplateId = draft.TemplateId,
                    Title = "Резюме",
                    ContentJson = draft.ContentJson,
                    ColorScheme = request?.ColorScheme,
                    FontFamily = request?.FontFamily,
                    Language = request?.Language,
                    BlocksOrder = request?.BlocksOrder is { Count: > 0 }
                        ? JsonSerializer.Serialize(request.BlocksOrder, JsonOptions)
                        : null
                };

                await using var photoStream = TryDecodePhotoDataUrl(request?.PhotoDataUrl);

                cancellationToken.ThrowIfCancellationRequested();
                var pdf = await pdfGenerator.GenerateAsync(snapshot, photoStream, cancellationToken);
                if (pdf.Length > MaxPdfBytes)
                    return new(null, "PDF перевищує ліміт розміру.", GuestResumeErrorType.TooLarge);

                _logger.LogInformation("Exported guest resume draft {DraftId}", draftId);
                return new(pdf, null);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "PDF export failed for draft {DraftId} ({ErrorType})", draftId, exception.GetType().Name);
                return new(null, "Не вдалося сформувати PDF.", GuestResumeErrorType.ExportFailed);
            }
        }

        private static MemoryStream? TryDecodePhotoDataUrl(string? photoDataUrl)
        {
            if (string.IsNullOrWhiteSpace(photoDataUrl) ||
                !photoDataUrl.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var commaIndex = photoDataUrl.IndexOf(',');
            if (commaIndex < 0 || commaIndex + 1 >= photoDataUrl.Length)
                return null;

            try
            {
                var bytes = Convert.FromBase64String(photoDataUrl[(commaIndex + 1)..]);
                if (bytes.Length == 0 || bytes.Length > MaxPhotoBytes)
                    return null;

                return new MemoryStream(bytes, writable: false);
            }
            catch (FormatException)
            {
                return null;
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
