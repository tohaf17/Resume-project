namespace ResumeMaker.Application.Options;

public sealed class StripeOptions
{
    public const string SectionName = "Stripe";
    public string SecretKey { get; set; } = string.Empty;
    public string WebhookSecret { get; set; } = string.Empty;
    public string SuccessUrl { get; set; } = "https://localhost:5001/payment/success";
    public string CancelUrl { get; set; } = "https://localhost:5001/payment/cancel";
    public int WebhookToleranceSeconds { get; set; } = 300;
}
