namespace ResumeMaker.Application.Interfaces.Services;

public interface IResumeExportQueue
{
    ValueTask EnqueueAsync(Guid jobId, CancellationToken cancellationToken = default);
    ValueTask<Guid> DequeueAsync(CancellationToken cancellationToken);
}