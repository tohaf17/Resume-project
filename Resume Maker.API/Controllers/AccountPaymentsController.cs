using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResumeMaker.Application.Interfaces.Services;

namespace Resume_Maker.Controllers;

[ApiController]
[Route("api/account")]
[Authorize]
public sealed class AccountPaymentsController(IPaymentService paymentService) : ControllerBase
{
    [HttpGet("payments")]
    public async Task<IActionResult> GetHistory([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken cancellationToken = default)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        if (page < 1 || pageSize is < 1 or > 100) return BadRequest(new { code = "INVALID_PAGING" });
        Response.Headers.CacheControl = "no-store";
        return Ok(await paymentService.GetHistoryAsync(userId, page, pageSize, cancellationToken));
    }

    [HttpGet("subscription")]
    public async Task<IActionResult> GetSubscription(CancellationToken cancellationToken = default)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        Response.Headers.CacheControl = "no-store";
        return Ok(await paymentService.GetSubscriptionAsync(userId, cancellationToken));
    }

    private bool TryGetUserId(out Guid userId) => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId) && userId != Guid.Empty;
}
