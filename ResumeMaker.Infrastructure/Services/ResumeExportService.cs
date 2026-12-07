using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.Services;

public sealed class ResumeExportService(
    AppDbContext dbContext,
    IResumeExportQueue exportQueue,
    IBlobStorageService blobStorageService,
    IEntitlementService? entitlementService = null,
    IOAuthIntegrationService? integrationService = null) : IResumeExportService
{
    private static readonly TimeSpan ArtifactTtl = TimeSpan.FromHours(24);
    private static readonly TimeSpan SignedUrlTtl = TimeSpan.FromMinutes(30);

    public async Task<EnqueueExportResponse?> EnqueueExportAsync(
        Guid userId,
        Guid resumeId,
        ExportFormat format,
        CancellationToken cancellationToken = default)
    {
        if (format == ExportFormat.Docx && entitlementService is not null &&
            !await entitlementService.HasFeatureAsync(userId, "EXPORT_DOCX", cancellationToken))
            throw new FeatureNotAvailableException("EXPORT_DOCX");

        var resume = await dbContext.Resumes
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);

        if (resume is null)
            return null;

        var now = DateTime.UtcNow;

        var existingJob = await dbContext.ExportJobs
            .AsNoTracking()
            .Where(j =>
                j.ResumeId == resume.Id &&
                j.UserId == userId &&
                j.Destination == ExportDestination.Local &&
                j.Format == format &&
                j.ResumeUpdatedAt == resume.UpdatedAt &&
                (j.Status == ExportStatus.Queued ||
                 j.Status == ExportStatus.Processing ||
                 (j.Status == ExportStatus.Completed && (j.ExpiresAt == null || j.ExpiresAt > now))))
            .OrderByDescending(j => j.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (existingJob is not null)
        {
            return new EnqueueExportResponse
            {
                JobId = existingJob.Id,
                Status = existingJob.Status.ToString()
            };
        }

        var snapshot = await BuildSnapshotAsync(resume, cancellationToken);

        var job = new ExportJob
        {
            Id = Guid.NewGuid(),
            ResumeId = resume.Id,
            UserId = userId,
            Format = format,
            Status = ExportStatus.Queued,
            SnapshotJson = JsonSerializer.Serialize(snapshot),
            ResumeUpdatedAt = resume.UpdatedAt,
            AttemptCount = 0,
            CreatedAt = now,
            ExpiresAt = now.Add(ArtifactTtl)
        };

        dbContext.ExportJobs.Add(job);
        await dbContext.SaveChangesAsync(cancellationToken);

        await exportQueue.EnqueueAsync(job.Id, cancellationToken);

        return new EnqueueExportResponse
        {
            JobId = job.Id,
            Status = job.Status.ToString()
        };
    }

    public async Task<EnqueueExportResponse?> EnqueueGoogleDriveExportAsync(
        Guid userId,
        Guid resumeId,
        ExportFormat format,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length > 128)
            throw new ArgumentException("Idempotency-Key є обов'язковим (до 128 символів).");
        var key = idempotencyKey.Trim();

        var resume = await dbContext.Resumes
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);
        if (resume is null)
            return null;

        if (format == ExportFormat.Docx && entitlementService is not null &&
            !await entitlementService.HasFeatureAsync(userId, "EXPORT_DOCX", cancellationToken))
            throw new FeatureNotAvailableException("EXPORT_DOCX");

        var existing = await dbContext.ExportJobs
            .AsNoTracking()
            .FirstOrDefaultAsync(j =>
                j.UserId == userId &&
                j.ResumeId == resume.Id &&
                j.Destination == ExportDestination.GoogleDrive &&
                j.IdempotencyKey == key,
                cancellationToken);
        if (existing is not null)
        {
            if (existing.Format != format)
                throw new IntegrationConflictException("IDEMPOTENCY_KEY_CONFLICT", "Idempotency-Key вже використано для іншого формату.");
            return new EnqueueExportResponse { JobId = existing.Id, Status = existing.Status.ToString() };
        }

        if (integrationService is null)
            throw new IntegrationConflictException("INTEGRATION_DISABLED", "Інтеграція Google Drive недоступна.");

        // Validates enabled provider + the user's OWN active grant (refreshing it when possible).
        await integrationService.GetValidUserAccessTokenAsync(userId, IntegrationProvider.GoogleDrive, cancellationToken);

        var snapshot = await BuildSnapshotAsync(resume, cancellationToken);
        var now = DateTime.UtcNow;
        var job = new ExportJob
        {
            Id = Guid.NewGuid(),
            ResumeId = resume.Id,
            UserId = userId,
            Format = format,
            Destination = ExportDestination.GoogleDrive,
            IdempotencyKey = key,
            Status = ExportStatus.Queued,
            SnapshotJson = JsonSerializer.Serialize(snapshot),
            ResumeUpdatedAt = resume.UpdatedAt,
            AttemptCount = 0,
            CreatedAt = now,
            ExpiresAt = null
        };

        dbContext.ExportJobs.Add(job);
        await dbContext.SaveChangesAsync(cancellationToken);
        await exportQueue.EnqueueAsync(job.Id, cancellationToken);

        return new EnqueueExportResponse { JobId = job.Id, Status = job.Status.ToString() };
    }

    private async Task<ExportSnapshot> BuildSnapshotAsync(Resume resume, CancellationToken cancellationToken)
    {
        ResumePhoto? photo = null;
        if (resume.CurrentPhotoId.HasValue)
        {
            photo = await dbContext.ResumePhotos
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    p => p.Id == resume.CurrentPhotoId.Value && p.ResumeId == resume.Id,
                    cancellationToken);
        }

        return new ExportSnapshot
        {
            ResumeId = resume.Id,
            TemplateId = resume.TemplateId,
            Title = resume.Title,
            ContentJson = string.IsNullOrWhiteSpace(resume.ContentJson) ? "{}" : resume.ContentJson,
            ColorScheme = resume.ColorScheme,
            FontFamily = resume.FontFamily,
            Language = resume.Language,
            BlocksOrder = resume.BlocksOrder,
            PhotoId = photo?.Id,
            PhotoBlobKey = photo?.BlobKey,
            PhotoContentType = photo?.ContentType,
            CropX = photo?.CropX,
            CropY = photo?.CropY,
            CropWidth = photo?.CropWidth,
            CropHeight = photo?.CropHeight,
            Zoom = photo?.Zoom
        };
    }

    public async Task<ExportJobStatusResponse?> GetJobStatusAsync(
        Guid userId,
        Guid resumeId,
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        var job = await dbContext.ExportJobs
            .FirstOrDefaultAsync(
                j => j.Id == jobId && j.ResumeId == resumeId && j.UserId == userId,
                cancellationToken);

        if (job is null)
            return null;

        var now = DateTime.UtcNow;
        if (job.Status == ExportStatus.Completed && job.ExpiresAt.HasValue && job.ExpiresAt.Value <= now)
        {
            job.Status = ExportStatus.Expired;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        string? downloadUrl = null;
        if (job.Status == ExportStatus.Completed && !string.IsNullOrWhiteSpace(job.FileKey))
        {
            downloadUrl = blobStorageService.GenerateSignedReadUrl(job.FileKey, SignedUrlTtl);
        }

        return new ExportJobStatusResponse
        {
            JobId = job.Id,
            Format = job.Format.ToString(),
            Status = job.Status.ToString(),
            Destination = job.Destination.ToString(),
            DownloadUrl = downloadUrl,
            DriveFileId = job.DriveFileId,
            WebViewLink = job.DriveWebViewLink,
            ErrorCode = job.ErrorCode,
            ErrorMessage = job.ErrorMessage,
            CreatedAt = job.CreatedAt,
            CompletedAt = job.CompletedAt,
            ExpiresAt = job.ExpiresAt
        };
    }
}
