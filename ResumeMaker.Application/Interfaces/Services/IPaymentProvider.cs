namespace ResumeMaker.Application.Interfaces.Services;

public sealed record PaymentCheckoutSession(string SessionId, string Url, string? PaymentIntentId);

public interface IPaymentProvider
{
    Task<PaymentCheckoutSession> CreateCheckoutSessionAsync(
        Guid paymentId,
        Guid tariffPlanId,
        string tariffName,
        decimal amount,
        string currency,
        int durationDays,
        string idempotencyKey,
        CancellationToken cancellationToken = default);
}
