using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.Services;

public sealed class EntitlementService(AppDbContext dbContext, TimeProvider timeProvider) : IEntitlementService
{
    public async Task<bool> HasFeatureAsync(Guid userId, string featureCode, CancellationToken cancellationToken = default)
    {
        var codes = await GetFeatureCodesAsync(userId, cancellationToken);
        return codes.Contains(featureCode);
    }

    public async Task<IReadOnlySet<string>> GetFeatureCodesAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var subscription = await dbContext.Subscriptions
            .AsNoTracking()
            .Where(subscription => subscription.UserId == userId &&
                                  subscription.Status == Domain.Enums.SubscriptionStatus.Active &&
                                  subscription.ExpiresAt > now)
            .OrderByDescending(subscription => subscription.ExpiresAt)
            .Select(subscription => subscription.TariffPlanId)
            .FirstOrDefaultAsync(cancellationToken);

        if (subscription == Guid.Empty)
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var codes = await dbContext.TariffPlanFeatures
            .AsNoTracking()
            .Where(link => link.TariffPlanId == subscription)
            .Select(link => link.Feature.Code)
            .ToListAsync(cancellationToken);
        return codes.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
