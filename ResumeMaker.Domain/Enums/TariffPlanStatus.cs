namespace ResumeMaker.Domain.Enums;

public enum SubscriptionStatus
{
    Active = 1,
    Expired = 2,
    Cancelled = 3
}

public enum PaymentStatus
{
    Pending = 1,
    Succeeded = 2,
    Failed = 3,
    Refunded = 4
}

public enum PaymentWebhookStatus
{
    Received = 1,
    Processed = 2,
    Ignored = 3,
    Failed = 4
}
