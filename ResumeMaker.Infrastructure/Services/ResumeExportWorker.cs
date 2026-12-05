using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.Services;

public sealed class ResumeExportWorker(
    IServiceScopeFactory scopeFactory,
    IResumeExportQueue exportQueue,
    IBlobStorageService blobStorageService,
    ILogger<ResumeExportWorker> logger) : BackgroundService
{
    private const int MaxAttempts = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var recoveryTask = RecoverOrphanedJobsLoopAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            Guid jobId;
            try
            {
                jobId = await exportQueue.DequeueAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            await ProcessJobAsync(jobId, stoppingToken);
        }

        await recoveryTask;
    }

    private async Task RecoverOrphanedJobsLoopAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);

                using var scope = scopeFactory.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var cutoff = DateTime.UtcNow.AddSeconds(-10);

                var stuckJobIds = await dbContext.ExportJobs
                    .AsNoTracking()
                    .Where(j => j.Status == ExportStatus.Queued && j.CreatedAt <= cutoff)
                    .Select(j => j.Id)
                    .Take(20)
                    .ToListAsync(stoppingToken);

                foreach (var id in stuckJobIds)
                {
                    await exportQueue.EnqueueAsync(id, stoppingToken);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error while recovering queued export jobs.");
            }
        }
    }

    public async Task ProcessJobAsync(Guid jobId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var generators = scope.ServiceProvider.GetServices<IResumeDocumentGenerator>();

        var job = await dbContext.ExportJobs
            .FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);

        if (job is null ||
            job.Status is ExportStatus.Completed or ExportStatus.Failed or ExportStatus.Expired)
        {
            return;
        }

        // Claim the job atomically so duplicate queue messages or multiple app instances
        // cannot process the same queued export at the same time.
        var claimed = await dbContext.ExportJobs
            .Where(j => j.Id == jobId && j.Status == ExportStatus.Queued)
            .ExecuteUpdateAsync(updates => updates
                .SetProperty(j => j.Status, ExportStatus.Processing)
                .SetProperty(j => j.AttemptCount, j => j.AttemptCount + 1), cancellationToken);
        if (claimed != 1)
            return;

        job = await dbContext.ExportJobs.FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is null)
            return;

        var startedAt = DateTime.UtcNow;
        var queueWaitMs = (startedAt - job.CreatedAt).TotalMilliseconds;

        var stopwatch = Stopwatch.StartNew();

        try
        {
            var generator = generators.FirstOrDefault(g => g.Format == job.Format);
            if (generator is null)
            {
                throw new ExportProcessingException("UNSUPPORTED_FORMAT", $"No generator registered for {job.Format}.");
            }

            var snapshot = JsonSerializer.Deserialize<ExportSnapshot>(job.SnapshotJson)
                ?? throw new ExportProcessingException("INVALID_SNAPSHOT", "Snapshot deserialization returned null.");

            Stream? photoStream = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(snapshot.PhotoBlobKey))
                {
                    photoStream = await OpenPhotoStreamSafeAsync(snapshot.PhotoBlobKey, cancellationToken);
                }

                var fileBytes = await generator.GenerateAsync(snapshot, photoStream, cancellationToken);
                if (fileBytes is null || fileBytes.Length == 0)
                {
                    throw new ExportProcessingException("EMPTY_ARTIFACT", "Generated file is empty.");
                }

                var isPdf = job.Format == ExportFormat.Pdf;
                var ext = isPdf ? "pdf" : "docx";
                var mime = isPdf
                    ? "application/pdf"
                    : "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

                var fileKey = $"exports/{job.ResumeId}/{job.Id}.{ext}";

                await using var artifactStream = new MemoryStream(fileBytes);
                await blobStorageService.UploadAsync(fileKey, artifactStream, mime, cancellationToken);

                stopwatch.Stop();

                job.FileKey = fileKey;
                job.Status = ExportStatus.Completed;
                job.CompletedAt = DateTime.UtcNow;
                job.ErrorCode = null;
                job.ErrorMessage = null;
                await dbContext.SaveChangesAsync(cancellationToken);

                logger.LogInformation(
                    "Export job {JobId} ({Format}) completed. QueueWaitMs={QueueWaitMs:F0}, GenerationMs={GenerationMs:F0}",
                    job.Id, job.Format, queueWaitMs, stopwatch.Elapsed.TotalMilliseconds);
            }
            finally
            {
                if (photoStream is not null)
                    await photoStream.DisposeAsync();
            }
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            var errorCode = ex is ExportProcessingException epe ? epe.ErrorCode : "EXPORT_GENERATION_ERROR";
            var safeMessage = ex is ExportProcessingException ? ex.Message : "Document generation failed.";

            logger.LogWarning(
                ex,
                "Export job {JobId} failed on attempt {Attempt}/{MaxAttempts} with ErrorCode={ErrorCode}",
                job.Id, job.AttemptCount, MaxAttempts, errorCode);

            if (job.AttemptCount < MaxAttempts && errorCode != "UNSUPPORTED_FORMAT")
            {
                job.Status = ExportStatus.Queued;
                job.ErrorCode = errorCode;
                job.ErrorMessage = safeMessage;
                await dbContext.SaveChangesAsync(cancellationToken);
                await exportQueue.EnqueueAsync(job.Id, cancellationToken);
            }
            else
            {
                job.Status = ExportStatus.Failed;
                job.CompletedAt = DateTime.UtcNow;
                job.ErrorCode = errorCode;
                job.ErrorMessage = safeMessage;
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }
    }

    private async Task<Stream?> OpenPhotoStreamSafeAsync(string blobKey, CancellationToken cancellationToken)
    {
        var blob = await blobStorageService.OpenReadAsync(blobKey, cancellationToken);
        return blob?.Content;
    }

    private sealed class ExportProcessingException(string errorCode, string message) : Exception(message)
    {
        public string ErrorCode { get; } = errorCode;
    }
}
