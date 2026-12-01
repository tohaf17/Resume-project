using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.Services;

public sealed class PhotoCleanupService(AppDbContext dbContext) : IPhotoCleanupService
{
    public Task EnqueueForDeletionAsync(
        Guid resumeId,
        IReadOnlyCollection<string> photoKeys,
        CancellationToken cancellationToken = default)
    {
        if (photoKeys.Count == 0)
        {
            return Task.CompletedTask;
        }

        var now = DateTime.UtcNow;

        foreach (var key in photoKeys)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            dbContext.PhotoCleanupOutbox.Add(new PhotoCleanupOutboxItem
            {
                Id = Guid.NewGuid(),
                ResumeId = resumeId,
                PhotoKey = key.Trim(),
                CreatedAt = now
            });
        }

        return Task.CompletedTask;
    }
}