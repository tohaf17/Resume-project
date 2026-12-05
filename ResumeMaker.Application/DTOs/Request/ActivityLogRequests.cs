namespace ResumeMaker.Application.DTOs.Request;

public sealed record ActivityLogQueryRequest(
    DateTime? From = null,
    DateTime? To = null,
    string? EventType = null,
    int Page = 1,
    int PageSize = 50);
