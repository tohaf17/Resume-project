using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;

namespace ResumeMaker.Application.Interfaces.Services;

public interface IAdminAuthService
{
    Task<(AdminLoginResponse? Response, string? Error)> LoginAsync(
        AdminLoginRequest request,
        CancellationToken token = default);

    Task<(string? LoginUrl, string? Token, string? Error)> IssueTelegramMagicLinkAsync(
        string? accessPhrase,
        long chatId,
        string? telegramUsername,
        CancellationToken cancellationToken = default);

    Task<(AdminLoginResponse? Response, string? Error)> RedeemMagicLinkAsync(
        string? magicToken,
        CancellationToken cancellationToken = default);
}
