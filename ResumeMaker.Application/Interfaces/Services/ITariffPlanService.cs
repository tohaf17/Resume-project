using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;

namespace ResumeMaker.Application.Interfaces.Services;

public interface ITariffPlanService
{
    Task<(TariffPlanResponse? Response, string? Error, bool Conflict)> CreateAsync(
        CreateTariffPlanRequest request,
        CancellationToken cancellationToken = default);

    Task<(TariffPlanResponse? Response, string? Error, bool Conflict)> UpdateAsync(
        Guid id,
        UpdateTariffPlanRequest request,
        CancellationToken cancellationToken = default);

    Task<TariffPlanResponse?> GetByIdAsync(Guid id, bool activeOnly, CancellationToken cancellationToken = default);
    Task<TariffPlanListResponse> GetPageAsync(int page, int pageSize, bool? isActive, CancellationToken cancellationToken = default);
    Task<(bool Found, bool InUse, string? Error)> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
