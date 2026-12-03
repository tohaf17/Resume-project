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

    Task<ExportJobStatusResponse?> GetJobStatusAsync(
        Guid userId,
        Guid resumeId,
        Guid jobId,
        CancellationToken cancellationToken = default);
}