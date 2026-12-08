using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments");
        builder.HasKey(payment => payment.Id);
        builder.Property(payment => payment.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(payment => payment.Currency).HasMaxLength(3).IsRequired();
        builder.Property(payment => payment.Status).HasConversion<string>().HasMaxLength(24).IsRequired();
        builder.Property(payment => payment.ExternalPaymentId).HasMaxLength(255);
        builder.Property(payment => payment.StripePaymentIntentId).HasMaxLength(255);
        builder.Property(payment => payment.TariffNameSnapshot).HasMaxLength(100).IsRequired();
        builder.Property(payment => payment.IdempotencyKey).HasMaxLength(255).IsRequired();
        builder.Property(payment => payment.CheckoutUrl).HasMaxLength(1000);
        builder.HasIndex(payment => new { payment.UserId, payment.IdempotencyKey }).IsUnique();
        builder.HasIndex(payment => payment.ExternalPaymentId).IsUnique().HasFilter("\"ExternalPaymentId\" IS NOT NULL");
        builder.HasIndex(payment => payment.StripePaymentIntentId).IsUnique().HasFilter("\"StripePaymentIntentId\" IS NOT NULL");
        builder.HasOne<TariffPlan>().WithMany().HasForeignKey(payment => payment.TariffPlanId).OnDelete(DeleteBehavior.Restrict);
    }
}
