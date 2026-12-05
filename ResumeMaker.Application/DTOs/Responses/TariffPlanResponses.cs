namespace ResumeMaker.Application.DTOs.Responses;

public sealed record FeatureResponse(Guid Id, string Code, string Name);

public sealed record TariffPlanResponse(
    Guid Id,
    string Name,
    decimal Price,
    string Currency,
    int DurationDays,
    bool IsActive,
    IReadOnlyList<FeatureResponse> Features,
    string RowVersion);

public sealed record TariffPlanListResponse(
    IReadOnlyList<TariffPlanResponse> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record CheckoutResponse(Guid PaymentId, string Status, string? PaymentUrl);

public sealed record PaymentStatusResponse(
    Guid PaymentId,
    string Status,
    string? SubscriptionStatus,
    DateTime? SubscriptionExpiresAt);

public sealed record PaymentHistoryItemResponse(
    Guid Id,
    string TariffPlan,
    decimal Amount,
    string Currency,
    string Status,
    DateTime CreatedAt,
    DateTime? PaidAt);

public sealed record PaymentHistoryResponse(
    IReadOnlyList<PaymentHistoryItemResponse> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record SubscriptionResponse(
    string TariffPlan,
    string Status,
    DateTime? ExpiresAt,
    IReadOnlyList<string> Features);
