using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Application.Interfaces.Services;

public interface IResumeExportService
{
    Task<EnqueueExportResponse?> EnqueueExportAsync(
        Guid userId,
        Guid resumeId,
        ExportFormat format,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Queues an export to the user's own Google Drive. Returns null if the resume is missing or foreign.
    /// </summary>
    Task<EnqueueExportResponse?> EnqueueGoogleDriveExportAsync(
        Guid userId,
        Guid resumeId,
        ExportFormat format,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<ExportJobStatusResponse?> GetJobStatusAsync(
        Guid userId,
        Guid resumeId,
        Guid jobId,
        CancellationToken cancellationToken = default);
}