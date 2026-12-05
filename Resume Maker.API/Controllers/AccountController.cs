using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Interfaces.Services;

namespace Resume_Maker.Controllers
{
    [ApiController]
    [Route("api/account")]
    [Authorize]
    public class AccountController : ControllerBase
    {
        private readonly IAccountDeletionService _accountDeletionService;
        private readonly IOutputCacheStore _outputCacheStore;

        public AccountController(
            IAccountDeletionService accountDeletionService,
            IOutputCacheStore outputCacheStore)
        {
            _accountDeletionService = accountDeletionService;
            _outputCacheStore = outputCacheStore;
        }

        [HttpDelete]
        [ProducesResponseType(StatusCodes.Status202Accepted)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> DeleteAccount(
            [FromBody] DeleteAccountRequest? request,
            CancellationToken cancellationToken)
        {
            if (!TryGetUserId(out var userId))
                return Unauthorized();

            var (response, error) = await _accountDeletionService.ScheduleDeletionAsync(
                userId, request, cancellationToken);

            if (error is not null || response is null)
                return BadRequest(new { message = error });

            // Одразу інвалідуємо кеш публічних резюме
            await _outputCacheStore.EvictByTagAsync("public-content", cancellationToken);

            return AcceptedAtAction(
                nameof(GetDeletionStatus),
                new { requestId = response.RequestId },
                new
                {
                    status = response.Status,
                    requestId = response.RequestId
                });
        }

        [HttpGet("deletion/{requestId:guid}")]
        [Authorize(Policy = "ReadAccountDeletionStatus")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetDeletionStatus(
            Guid requestId,
            CancellationToken cancellationToken)
        {
            if (!TryGetUserId(out var userId))
                return Unauthorized();

            var status = await _accountDeletionService.GetStatusByRequestIdAsync(
                userId, requestId, cancellationToken);

            if (status is null)
                return NotFound(new { message = "Заявку на видалення не знайдено." });

            return Ok(status);
        }

        private bool TryGetUserId(out Guid userId)
        {
            var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(claim, out userId) && userId != Guid.Empty;
        }
    }
}