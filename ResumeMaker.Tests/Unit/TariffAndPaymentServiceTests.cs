using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Services;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public sealed class TariffAndPaymentServiceTests : IDisposable
{
    private readonly AppDbContext _dbContext;
    private readonly Guid _userId = Guid.NewGuid();
    private readonly FakePaymentProvider _provider = new();
    private readonly PaymentService _paymentService;
    private readonly TariffPlanService _tariffService;
    private readonly StripeOptions _stripeOptions = new() { WebhookSecret = "whsec_test" };

    public TariffAndPaymentServiceTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"TariffPaymentTests_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _dbContext = new AppDbContext(options);
        _dbContext.Database.EnsureCreated();
        _dbContext.Users.Add(new User { Id = _userId, Role = ResumeMaker.Domain.Enums.UserRole.User, CreatedAt = DateTime.UtcNow });
        _dbContext.SaveChanges();
        _tariffService = new TariffPlanService(_dbContext, TimeProvider.System);
        _paymentService = new PaymentService(_dbContext, _provider, new EntitlementService(_dbContext, TimeProvider.System), Options.Create(_stripeOptions), TimeProvider.System);
    }

    [Fact]
    public async Task TariffCrud_ValidatesFeatures_AndPublicListContainsOnlyActivePlans()
    {
        var feature = await _dbContext.Features.FirstAsync();
        var created = await _tariffService.CreateAsync(new CreateTariffPlanRequest("Pro", 199, "uah", 30, [feature.Id]));

        Assert.Null(created.Error);
        Assert.NotNull(created.Response);
        Assert.Equal("UAH", created.Response!.Currency);
        Assert.Single(created.Response.Features);

        var publicPlans = await _tariffService.GetPageAsync(1, 100, true);
        Assert.Contains(publicPlans.Items, plan => plan.Name == "Pro");

        var invalid = await _tariffService.CreateAsync(new CreateTariffPlanRequest("Broken", 10, "UAH", 30, [Guid.NewGuid()]));
        Assert.Contains("featureId", invalid.Error);
    }

    [Fact]
    public async Task Checkout_IsIdempotent_AndPaidWebhookActivatesSubscriptionOnce()
    {
        var plan = await CreatePlanAsync();
        var first = await _paymentService.CreateCheckoutAsync(_userId, new CreateCheckoutRequest(plan.Id), "checkout-key-1");
        var second = await _paymentService.CreateCheckoutAsync(_userId, new CreateCheckoutRequest(plan.Id), "checkout-key-1");

        Assert.NotNull(first.Response);
        Assert.Equal(first.Response!.PaymentId, second.Response!.PaymentId);
        Assert.Equal(1, _provider.Calls);

        var body = """
        {
          "id": "evt_test_1",
          "type": "checkout.session.completed",
          "data": { "object": {
            "id": "cs_test_1",
            "payment_status": "paid",
            "amount_total": 19900,
            "currency": "uah",
            "metadata": { "paymentId": "PAYMENT_ID" }
          }}
        }
        """.Replace("PAYMENT_ID", first.Response.PaymentId.ToString(), StringComparison.Ordinal);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_stripeOptions.WebhookSecret));
        var signature = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{body}"))).ToLowerInvariant();

        Assert.True(await _paymentService.ProcessWebhookAsync(body, $"t={timestamp},v1={signature}"));
        Assert.True(await _paymentService.ProcessWebhookAsync(body, $"t={timestamp},v1={signature}"));

        var status = await _paymentService.GetStatusAsync(_userId, first.Response.PaymentId);
        Assert.Equal("Succeeded", status!.Status);
        Assert.Equal("Active", status.SubscriptionStatus);
        Assert.Single(_dbContext.Subscriptions);
    }

    [Fact]
    public async Task Checkout_RetriesTheSamePendingPaymentAfterProviderFailure()
    {
        var plan = await CreatePlanAsync();
        _provider.FailNext = true;

        var failed = await _paymentService.CreateCheckoutAsync(
            _userId, new CreateCheckoutRequest(plan.Id), "retry-key");
        var retried = await _paymentService.CreateCheckoutAsync(
            _userId, new CreateCheckoutRequest(plan.Id), "retry-key");

        Assert.Null(failed.Response);
        Assert.NotNull(retried.Response);
        Assert.Equal("provider unavailable", failed.Error);
        Assert.Single(_dbContext.Payments);
        Assert.Equal(2, _provider.Calls);
    }

    private async Task<TariffPlan> CreatePlanAsync()
    {
        var feature = await _dbContext.Features.FirstAsync();
        var result = await _tariffService.CreateAsync(new CreateTariffPlanRequest("Pro", 199, "UAH", 30, [feature.Id]));
        Assert.NotNull(result.Response);
        var plan = await _dbContext.TariffPlans.SingleAsync(plan => plan.Id == result.Response!.Id);
        return plan;
    }

    public void Dispose() => _dbContext.Dispose();

    private sealed class FakePaymentProvider : IPaymentProvider
    {
        public int Calls { get; private set; }
        public bool FailNext { get; set; }

        public Task<PaymentCheckoutSession> CreateCheckoutSessionAsync(Guid paymentId, Guid tariffPlanId, string tariffName, decimal amount, string currency, int durationDays, string idempotencyKey, CancellationToken cancellationToken = default)
        {
            Calls++;
            if (FailNext)
            {
                FailNext = false;
                throw new PaymentProviderUnavailableException("provider unavailable");
            }
            return Task.FromResult(new PaymentCheckoutSession("cs_test_1", "https://checkout.stripe.test/cs_test_1", "pi_test_1"));
        }
    }
}
