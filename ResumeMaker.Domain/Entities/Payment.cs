using ResumeMaker.Domain.Enums;

namespace ResumeMaker.Domain.Entities;

public sealed class Payment
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid TariffPlanId { get; set; }
    public Guid? SubscriptionId { get; set; }
    public string? ExternalPaymentId { get; set; }
    public string? StripePaymentIntentId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "UAH";
    public PaymentStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public int DurationDaysSnapshot { get; set; }
    public string TariffNameSnapshot { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string? CheckoutUrl { get; set; }
}
