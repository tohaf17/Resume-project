using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> builder)
    {
        builder.ToTable("Subscriptions");
        builder.HasKey(subscription => subscription.Id);
        builder.Property(subscription => subscription.Status).HasConversion<string>().HasMaxLength(24).IsRequired();
        builder.Property(subscription => subscription.RowVersion).IsRowVersion().IsConcurrencyToken().IsRequired(false);
        builder.HasIndex(subscription => new { subscription.UserId, subscription.Status });
        builder.HasOne(subscription => subscription.TariffPlan).WithMany().HasForeignKey(subscription => subscription.TariffPlanId).OnDelete(DeleteBehavior.Restrict);
    }
}
