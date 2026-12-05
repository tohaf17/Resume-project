using ResumeMaker.Domain.Enums;

namespace ResumeMaker.Domain.Entities;

public sealed class PaymentWebhookEvent
{
    public Guid Id { get; set; }
    public string Provider { get; set; } = "Stripe";
    public string ExternalEventId { get; set; } = string.Empty;
    public Guid? PaymentId { get; set; }
    public DateTime ReceivedAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
    public PaymentWebhookStatus Status { get; set; }
}
