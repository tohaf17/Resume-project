using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using ResumeMaker.Application.Interfaces.Services;

namespace Resume_Maker.Controllers;

[ApiController]
[Route("api/tariff-plans")]
[AllowAnonymous]
[OutputCache(PolicyName = "public-content")]
public sealed class TariffPlansController(ITariffPlanService tariffPlanService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetPublic(CancellationToken cancellationToken = default)
    {
        var result = await tariffPlanService.GetPageAsync(1, 100, true, cancellationToken);
        return Ok(result.Items);
    }
}
