using System;
using System.Collections.Generic;
using System.Text;

namespace ResumeMaker.Application.Interfaces.Services;

public interface IPhotoCleanupService
{
    Task EnqueueForDeletionAsync(
        Guid resumeId,
        IReadOnlyCollection<string> photoKeys,
        CancellationToken cancellationToken = default);
}