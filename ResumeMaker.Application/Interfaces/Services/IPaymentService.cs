using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;

namespace ResumeMaker.Application.Interfaces.Services;

public interface IPaymentService
{
    Task<(CheckoutResponse? Response, string? Error, bool Conflict)> CreateCheckoutAsync(
        Guid userId,
        CreateCheckoutRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<PaymentStatusResponse?> GetStatusAsync(Guid userId, Guid paymentId, CancellationToken cancellationToken = default);
    Task<PaymentHistoryResponse> GetHistoryAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<SubscriptionResponse> GetSubscriptionAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<bool> ProcessWebhookAsync(string rawBody, string signature, CancellationToken cancellationToken = default);
}
