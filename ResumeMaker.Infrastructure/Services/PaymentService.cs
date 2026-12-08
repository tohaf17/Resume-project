using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.Services;

public sealed class PaymentService(
    AppDbContext dbContext,
    IPaymentProvider paymentProvider,
    IEntitlementService entitlementService,
    IOptions<StripeOptions> stripeOptions,
    TimeProvider timeProvider,
    IActivityLogService? activityLogService = null) : IPaymentService
{
    private readonly StripeOptions _stripeOptions = stripeOptions.Value;

    public async Task<(CheckoutResponse? Response, string? Error, bool Conflict)> CreateCheckoutAsync(
        Guid userId,
        CreateCheckoutRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return (null, "Idempotency-Key є обов'язковим.", false);

        var plan = await dbContext.TariffPlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.TariffPlanId, cancellationToken);
        if (plan is null || !plan.IsActive)
            return (null, "Тариф не знайдено або деактивовано.", false);
        if (plan.Price <= 0)
            return (null, "Free-тариф не потребує checkout.", false);

        Payment payment;
        var existing = await dbContext.Payments
            .FirstOrDefaultAsync(p => p.UserId == userId && p.IdempotencyKey == idempotencyKey, cancellationToken);
        if (existing is not null)
        {
            if (existing.TariffPlanId != plan.Id)
                return (null, "Idempotency-Key вже використано для іншого тарифу.", true);
            if (!string.IsNullOrWhiteSpace(existing.CheckoutUrl) || existing.Status != PaymentStatus.Pending)
                return (new CheckoutResponse(existing.Id, existing.Status.ToString(), existing.CheckoutUrl), null, false);

            // Reuse a pending payment after a provider failure instead of creating a duplicate.
            payment = existing;
        }
        else
        {
            var now = timeProvider.GetUtcNow().UtcDateTime;
            payment = new Payment
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                TariffPlanId = plan.Id,
                Amount = plan.Price,
                Currency = plan.Currency,
                Status = PaymentStatus.Pending,
                CreatedAt = now,
                UpdatedAt = now,
                DurationDaysSnapshot = plan.DurationDays,
                TariffNameSnapshot = plan.Name,
                IdempotencyKey = idempotencyKey.Trim()
            };
            dbContext.Payments.Add(payment);
            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex)
            {
                dbContext.Entry(payment).State = EntityState.Detached;
                payment = await dbContext.Payments.FirstOrDefaultAsync(
                    p => p.UserId == userId && p.IdempotencyKey == idempotencyKey,
                    cancellationToken)
                    ?? throw new InvalidOperationException("Payment idempotency conflict could not be resolved.", ex);
                if (payment.TariffPlanId != plan.Id)
                    return (null, "Idempotency-Key вже використано для іншого тарифу.", true);
                if (!string.IsNullOrWhiteSpace(payment.CheckoutUrl) || payment.Status != PaymentStatus.Pending)
                    return (new CheckoutResponse(payment.Id, payment.Status.ToString(), payment.CheckoutUrl), null, false);
            }
        }

        try
        {
            var session = await paymentProvider.CreateCheckoutSessionAsync(
                payment.Id, plan.Id, plan.Name, plan.Price, plan.Currency, plan.DurationDays,
                idempotencyKey.Trim(), cancellationToken);
            payment.ExternalPaymentId = session.SessionId;
            payment.StripePaymentIntentId = session.PaymentIntentId;
            payment.CheckoutUrl = session.Url;
            payment.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
            await dbContext.SaveChangesAsync(cancellationToken);
            return (new CheckoutResponse(payment.Id, payment.Status.ToString(), payment.CheckoutUrl), null, false);
        }
        catch (PaymentProviderUnavailableException ex)
        {
            return (null, ex.Message, false);
        }
    }

    public async Task<PaymentStatusResponse?> GetStatusAsync(Guid userId, Guid paymentId, CancellationToken cancellationToken = default)
    {
        var payment = await dbContext.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == paymentId && p.UserId == userId, cancellationToken);
        if (payment is null)
            return null;
        var subscription = payment.SubscriptionId.HasValue
            ? await dbContext.Subscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == payment.SubscriptionId.Value, cancellationToken)
            : null;
        return new PaymentStatusResponse(payment.Id, payment.Status.ToString(), subscription?.Status.ToString(), subscription?.ExpiresAt);
    }

    public async Task<PaymentHistoryResponse> GetHistoryAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = dbContext.Payments.AsNoTracking().Where(payment => payment.UserId == userId);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(payment => payment.CreatedAt).ThenBy(payment => payment.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(payment => new PaymentHistoryItemResponse(payment.Id, payment.TariffNameSnapshot, payment.Amount, payment.Currency, payment.Status.ToString(), payment.CreatedAt, payment.PaidAt))
            .ToListAsync(cancellationToken);
        return new PaymentHistoryResponse(items, total, page, pageSize);
    }

    public async Task<SubscriptionResponse> GetSubscriptionAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var subscription = await dbContext.Subscriptions.AsNoTracking()
            .Include(s => s.TariffPlan)
            .Where(s => s.UserId == userId && s.Status == SubscriptionStatus.Active && s.ExpiresAt > now)
            .OrderByDescending(s => s.ExpiresAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (subscription is null)
            return new SubscriptionResponse("Free", "Active", null, []);
        var features = await entitlementService.GetFeatureCodesAsync(userId, cancellationToken);
        return new SubscriptionResponse(subscription.TariffPlan.Name, subscription.Status.ToString(), subscription.ExpiresAt, features.OrderBy(code => code).ToArray());
    }

    public async Task<bool> ProcessWebhookAsync(string rawBody, string signature, CancellationToken cancellationToken = default)
    {
        if (!ValidateSignature(rawBody, signature))
            return false;

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(rawBody);
        }
        catch (JsonException)
        {
            return false;
        }

        using var parsedDocument = document;
        var root = parsedDocument.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return false;

        var eventId = root.TryGetProperty("id", out var eventIdElement) ? eventIdElement.GetString() : null;
        var eventType = root.TryGetProperty("type", out var eventTypeElement) ? eventTypeElement.GetString() : null;
        if (string.IsNullOrWhiteSpace(eventId) || string.IsNullOrWhiteSpace(eventType))
            return false;
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        if (await dbContext.PaymentWebhookEvents.AnyAsync(e => e.Provider == "Stripe" && e.ExternalEventId == eventId, cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return true;
        }

        if (!root.TryGetProperty("data", out var data) || !data.TryGetProperty("object", out var session))
            return false;

        var sessionId = session.TryGetProperty("id", out var sessionIdElement) ? sessionIdElement.GetString() : null;
        var metadata = session.TryGetProperty("metadata", out var metadataElement) ? metadataElement : default;
        var paymentIdRaw = metadata.ValueKind == JsonValueKind.Object && metadata.TryGetProperty("paymentId", out var paymentIdElement)
            ? paymentIdElement.GetString()
            : null;
        if (!Guid.TryParse(paymentIdRaw, out var paymentId) || string.IsNullOrWhiteSpace(sessionId))
            return false;

        var payment = await dbContext.Payments.FirstOrDefaultAsync(p => p.Id == paymentId, cancellationToken);
        if (payment is null || (payment.ExternalPaymentId is not null && payment.ExternalPaymentId != sessionId))
            return false;

        var receivedEvent = new PaymentWebhookEvent
        {
            Id = Guid.NewGuid(),
            Provider = "Stripe",
            ExternalEventId = eventId,
            PaymentId = payment.Id,
            ReceivedAt = timeProvider.GetUtcNow().UtcDateTime,
            Status = PaymentWebhookStatus.Received
        };
        dbContext.PaymentWebhookEvents.Add(receivedEvent);

        if (eventType is "checkout.session.async_payment_failed" or "checkout.session.expired")
        {
            if (payment.Status == PaymentStatus.Pending)
            {
                payment.Status = PaymentStatus.Failed;
                payment.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
            }
            receivedEvent.Status = PaymentWebhookStatus.Processed;
            receivedEvent.ProcessedAt = timeProvider.GetUtcNow().UtcDateTime;
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }

        if (eventType is not ("checkout.session.completed" or "checkout.session.async_payment_succeeded"))
        {
            receivedEvent.Status = PaymentWebhookStatus.Ignored;
            receivedEvent.ProcessedAt = timeProvider.GetUtcNow().UtcDateTime;
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }

        var paymentStatus = session.TryGetProperty("payment_status", out var paymentStatusElement) ? paymentStatusElement.GetString() : null;
        var amountTotal = session.TryGetProperty("amount_total", out var amountElement) && amountElement.TryGetInt64(out var amount) ? amount : -1;
        var currency = session.TryGetProperty("currency", out var currencyElement) ? currencyElement.GetString() : null;
        if (!string.Equals(paymentStatus, "paid", StringComparison.OrdinalIgnoreCase) ||
            amountTotal != ToMinorUnits(payment.Amount) ||
            !string.Equals(currency, payment.Currency, StringComparison.OrdinalIgnoreCase))
        {
            receivedEvent.Status = PaymentWebhookStatus.Failed;
            receivedEvent.ProcessedAt = timeProvider.GetUtcNow().UtcDateTime;
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        if (payment.Status == PaymentStatus.Pending)
        {
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var subscription = await dbContext.Subscriptions.FirstOrDefaultAsync(
                s => s.UserId == payment.UserId && s.TariffPlanId == payment.TariffPlanId && s.Status == SubscriptionStatus.Active,
                cancellationToken);
            if (subscription is null)
            {
                var otherSubscriptions = await dbContext.Subscriptions.Where(s => s.UserId == payment.UserId && s.Status == SubscriptionStatus.Active).ToListAsync(cancellationToken);
                foreach (var other in otherSubscriptions) other.Status = SubscriptionStatus.Cancelled;
                subscription = new Subscription
                {
                    Id = Guid.NewGuid(),
                    UserId = payment.UserId,
                    TariffPlanId = payment.TariffPlanId,
                    Status = SubscriptionStatus.Active,
                    StartedAt = now,
                    ExpiresAt = now.AddDays(payment.DurationDaysSnapshot)
                };
                dbContext.Subscriptions.Add(subscription);
            }
            else
            {
                subscription.ExpiresAt = (subscription.ExpiresAt > now ? subscription.ExpiresAt : now).AddDays(payment.DurationDaysSnapshot);
            }
            payment.SubscriptionId = subscription.Id;
            payment.Status = PaymentStatus.Succeeded;
            payment.PaidAt = now;
            payment.UpdatedAt = now;
            var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == payment.UserId, cancellationToken);
            if (user is not null) user.TariffPlanId = payment.TariffPlanId;
            if (activityLogService is not null)
            {
                await activityLogService.PublishAsync(
                    "PaymentReceived", payment.UserId, "User",
                    new Dictionary<string, string?>
                    {
                        ["status"] = payment.Status.ToString(),
                        ["tariffPlanId"] = payment.TariffPlanId.ToString(),
                        ["amount"] = payment.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["currency"] = payment.Currency
                    },
                    eventId: payment.Id,
                    cancellationToken: cancellationToken);
            }
        }

        receivedEvent.Status = PaymentWebhookStatus.Processed;
        receivedEvent.ProcessedAt = timeProvider.GetUtcNow().UtcDateTime;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private bool ValidateSignature(string body, string header)
    {
        if (string.IsNullOrWhiteSpace(_stripeOptions.WebhookSecret) || string.IsNullOrWhiteSpace(header)) return false;
        long timestamp = 0;
        var signatures = new List<string>();
        foreach (var part in header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pair = part.Split('=', 2);
            if (pair.Length != 2) continue;
            if (pair[0] == "t") long.TryParse(pair[1], out timestamp);
            if (pair[0] == "v1") signatures.Add(pair[1]);
        }
        var now = timeProvider.GetUtcNow().ToUnixTimeSeconds();
        if (timestamp <= 0 || Math.Abs(now - timestamp) > _stripeOptions.WebhookToleranceSeconds) return false;
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_stripeOptions.WebhookSecret));
        var expected = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{body}"))).ToLowerInvariant();
        return signatures.Any(signature => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(signature)));
    }

    private static long ToMinorUnits(decimal amount) => checked((long)Math.Round(amount * 100m, 0, MidpointRounding.AwayFromZero));
}
