using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Application.Interfaces.Services;

public interface IResumeDocumentGenerator
{
    ExportFormat Format { get; }

    Task<byte[]> GenerateAsync(
        ExportSnapshot snapshot,
        Stream? photoStream,
        CancellationToken cancellationToken = default);
}