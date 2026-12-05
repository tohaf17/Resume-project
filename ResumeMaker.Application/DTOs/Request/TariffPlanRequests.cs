namespace ResumeMaker.Application.DTOs.Request;

public sealed record CreateTariffPlanRequest(
    string? Name,
    decimal Price,
    string? Currency,
    int DurationDays,
    IReadOnlyCollection<Guid>? FeatureIds,
    bool IsActive = true);

public sealed record UpdateTariffPlanRequest(
    string? Name,
    decimal Price,
    string? Currency,
    int DurationDays,
    IReadOnlyCollection<Guid>? FeatureIds,
    bool IsActive,
    string? RowVersion);

public sealed record CreateCheckoutRequest(Guid TariffPlanId);
