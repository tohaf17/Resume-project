namespace ResumeMaker.Application.Interfaces.Services;

public interface IEntitlementService
{
    Task<bool> HasFeatureAsync(Guid userId, string featureCode, CancellationToken cancellationToken = default);
    Task<IReadOnlySet<string>> GetFeatureCodesAsync(Guid userId, CancellationToken cancellationToken = default);
}
