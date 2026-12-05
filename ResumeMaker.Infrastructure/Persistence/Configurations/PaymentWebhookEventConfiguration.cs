using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class PaymentWebhookEventConfiguration : IEntityTypeConfiguration<PaymentWebhookEvent>
{
    public void Configure(EntityTypeBuilder<PaymentWebhookEvent> builder)
    {
        builder.ToTable("PaymentWebhookEvents");
        builder.HasKey(paymentEvent => paymentEvent.Id);
        builder.Property(paymentEvent => paymentEvent.Provider).HasMaxLength(32).IsRequired();
        builder.Property(paymentEvent => paymentEvent.ExternalEventId).HasMaxLength(255).IsRequired();
        builder.Property(paymentEvent => paymentEvent.Status).HasConversion<string>().HasMaxLength(24).IsRequired();
        builder.HasIndex(paymentEvent => new { paymentEvent.Provider, paymentEvent.ExternalEventId }).IsUnique();
    }
}
