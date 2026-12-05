using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;

namespace ResumeMaker.Application.Interfaces.Services
{
    public interface IAccountDeletionService
    {
        Task<(AccountDeletionStatusResponse? Response, string? Error)> ScheduleDeletionAsync(
            Guid userId,
            DeleteAccountRequest? request,
            CancellationToken cancellationToken = default);

        Task<AccountDeletionStatusResponse?> GetStatusByRequestIdAsync(
            Guid requestId,
            string? statusAccessToken,
            CancellationToken cancellationToken = default);
    }
}
