using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class TariffPlanFeatureConfiguration : IEntityTypeConfiguration<TariffPlanFeature>
{
    public void Configure(EntityTypeBuilder<TariffPlanFeature> builder)
    {
        builder.ToTable("TariffPlanFeatures");
        builder.HasKey(link => new { link.TariffPlanId, link.FeatureId });
        builder.HasOne(link => link.TariffPlan).WithMany(plan => plan.Features).HasForeignKey(link => link.TariffPlanId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(link => link.Feature).WithMany().HasForeignKey(link => link.FeatureId).OnDelete(DeleteBehavior.Restrict);
    }
}
