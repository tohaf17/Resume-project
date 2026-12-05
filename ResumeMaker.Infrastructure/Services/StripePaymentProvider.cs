using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;
using System.Net.Http;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;

namespace ResumeMaker.Infrastructure.Services;

public sealed class StripePaymentProvider(
    HttpClient httpClient,
    IOptions<StripeOptions> options) : IPaymentProvider
{
    private readonly StripeOptions _options = options.Value;

    public async Task<PaymentCheckoutSession> CreateCheckoutSessionAsync(
        Guid paymentId,
        Guid tariffPlanId,
        string tariffName,
        decimal amount,
        string currency,
        int durationDays,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.SecretKey))
            throw new PaymentProviderUnavailableException("Stripe secret key is not configured.");

        var request = new HttpRequestMessage(HttpMethod.Post, "https://api.stripe.com/v1/checkout/sessions");
        var auth = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{_options.SecretKey}:"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", auth);
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["mode"] = "payment",
            ["line_items[0][price_data][currency]"] = currency.ToLowerInvariant(),
            ["line_items[0][price_data][product_data][name]"] = tariffName,
            ["line_items[0][price_data][product_data][description]"] = $"Resume Maker subscription for {durationDays} days",
            ["line_items[0][price_data][unit_amount]"] = ToMinorUnits(amount).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["line_items[0][quantity]"] = "1",
            ["client_reference_id"] = paymentId.ToString(),
            ["metadata[paymentId]"] = paymentId.ToString(),
            ["metadata[tariffPlanId]"] = tariffPlanId.ToString(),
            ["success_url"] = _options.SuccessUrl,
            ["cancel_url"] = _options.CancelUrl
        });

        using var response = await httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new PaymentProviderUnavailableException($"Stripe request failed with status {(int)response.StatusCode}.");

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var sessionId = root.GetProperty("id").GetString();
        var url = root.GetProperty("url").GetString();
        if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(url))
            throw new PaymentProviderUnavailableException("Stripe returned an incomplete checkout session.");

        var paymentIntentId = root.TryGetProperty("payment_intent", out var intent) && intent.ValueKind == JsonValueKind.String
            ? intent.GetString()
            : null;
        return new PaymentCheckoutSession(sessionId, url, paymentIntentId);
    }

    private static long ToMinorUnits(decimal amount) => checked((long)Math.Round(amount * 100m, 0, MidpointRounding.AwayFromZero));
}

public sealed class PaymentProviderUnavailableException(string message) : Exception(message);
