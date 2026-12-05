namespace ResumeMaker.Domain.Entities;

public sealed class TariffPlanFeature
{
    public Guid TariffPlanId { get; set; }
    public Guid FeatureId { get; set; }
    public TariffPlan TariffPlan { get; set; } = null!;
    public Feature Feature { get; set; } = null!;
}
