using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Interfaces.Services;

namespace Resume_Maker.Controllers;

[ApiController]
[Route("api/payments")]
public sealed class PaymentsController(IPaymentService paymentService) : ControllerBase
{
    [HttpPost("checkout")]
    [Authorize]
    public async Task<IActionResult> CreateCheckout([FromBody] CreateCheckoutRequest request, CancellationToken cancellationToken = default)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        var key = Request.Headers["Idempotency-Key"].ToString();
        var result = await paymentService.CreateCheckoutAsync(userId, request, key, cancellationToken);
        if (result.Conflict) return Conflict(new { code = "PAYMENT_IDEMPOTENCY_CONFLICT", message = result.Error });
        if (result.Response is null) return StatusCode(StatusCodes.Status503ServiceUnavailable, new { code = "PAYMENT_PROVIDER_UNAVAILABLE", message = result.Error });
        return Ok(result.Response);
    }

    [HttpPost("stripe/webhook")]
    [AllowAnonymous]
    public async Task<IActionResult> StripeWebhook(CancellationToken cancellationToken = default)
    {
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync(cancellationToken);
        var signature = Request.Headers["Stripe-Signature"].ToString();
        var accepted = await paymentService.ProcessWebhookAsync(body, signature, cancellationToken);
        return accepted ? Ok() : BadRequest();
    }

    [HttpGet("{paymentId:guid}/status")]
    [Authorize]
    public async Task<IActionResult> GetStatus(Guid paymentId, CancellationToken cancellationToken = default)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        var result = await paymentService.GetStatusAsync(userId, paymentId, cancellationToken);
        if (result is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return Ok(result);
    }

    private bool TryGetUserId(out Guid userId) => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId) && userId != Guid.Empty;
}
