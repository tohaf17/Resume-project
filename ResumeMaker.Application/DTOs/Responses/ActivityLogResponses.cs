namespace ResumeMaker.Application.DTOs.Responses;

public sealed record ActivityLogItemResponse(
    Guid Id,
    Guid? UserId,
    string? ActorRole,
    string EventType,
    IReadOnlyDictionary<string, string?> EventData,
    DateTime CreatedAt,
    string? CorrelationId);

public sealed record ActivityLogPageResponse(
    IReadOnlyList<ActivityLogItemResponse> Items,
    int TotalCount,
    int Page,
    int PageSize);
