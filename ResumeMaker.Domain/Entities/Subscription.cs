using ResumeMaker.Domain.Enums;

namespace ResumeMaker.Domain.Entities;

public sealed class Subscription
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid TariffPlanId { get; set; }
    public SubscriptionStatus Status { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public byte[]? RowVersion { get; set; }
    public TariffPlan TariffPlan { get; set; } = null!;
}
