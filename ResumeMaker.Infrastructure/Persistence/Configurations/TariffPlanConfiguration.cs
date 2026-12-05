using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class TariffPlanConfiguration : IEntityTypeConfiguration<TariffPlan>
{
    public void Configure(EntityTypeBuilder<TariffPlan> builder)
    {
        builder.ToTable("TariffPlans");
        builder.HasKey(plan => plan.Id);
        builder.Property(plan => plan.Name).HasMaxLength(100).IsRequired();
        builder.Property(plan => plan.Price).HasPrecision(18, 2).IsRequired();
        builder.Property(plan => plan.Currency).HasMaxLength(3).IsRequired();
        builder.Property(plan => plan.DurationDays).IsRequired();
        builder.Property(plan => plan.RowVersion).IsRowVersion().IsConcurrencyToken().IsRequired(false);
        builder.HasIndex(plan => plan.Name).IsUnique();
        builder.HasData(new TariffPlan
        {
            Id = Guid.Parse("20000000-0000-0000-0000-000000000001"),
            Name = "Free",
            Price = 0m,
            Currency = "UAH",
            DurationDays = 0,
            IsActive = true,
            CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            UpdatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        });
    }
}
