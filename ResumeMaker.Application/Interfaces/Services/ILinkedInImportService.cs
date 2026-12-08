using ResumeMaker.Application.DTOs.Integrations;

namespace ResumeMaker.Application.Interfaces.Services;

public interface ILinkedInImportService
{
    /// <summary>
    /// Returns null when the requested resume does not exist or belongs to another user.
    /// </summary>
    Task<LinkedInImportResponse?> ImportAsync(
        Guid userId,
        LinkedInImportRequest request,
        CancellationToken cancellationToken = default);
}
