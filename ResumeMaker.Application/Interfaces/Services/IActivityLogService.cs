using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;

namespace ResumeMaker.Application.Interfaces.Services;

public interface IActivityLogService
{
    Task<ActivityLogPageResponse> GetPageAsync(ActivityLogQueryRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ActivityLogItemResponse>> GetForExportAsync(ActivityLogQueryRequest request, int limit, CancellationToken cancellationToken = default);
    Task<bool> PublishAsync(
        string eventType,
        Guid? userId,
        string? actorRole,
        IReadOnlyDictionary<string, string?> eventData,
        string? ipAddress = null,
        string? correlationId = null,
        Guid? eventId = null,
        CancellationToken cancellationToken = default);
}
