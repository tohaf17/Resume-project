using ResumeMaker.Application.DTOs.Integrations;
using ResumeMaker.Domain.Enums;

namespace ResumeMaker.Application.Interfaces.Services;

public interface IOAuthProviderClient
{
    string BuildAuthorizationUrl(
        IntegrationProvider provider,
        bool isAdmin,
        string state,
        string codeChallenge);

    Task<OAuthTokenExchangeResult> ExchangeCodeAsync(
        IntegrationProvider provider,
        bool isAdmin,
        string code,
        string codeVerifier,
        CancellationToken cancellationToken = default);

    Task<OAuthTokenExchangeResult> RefreshAccessTokenAsync(
        IntegrationProvider provider,
        string refreshToken,
        CancellationToken cancellationToken = default);

    Task<bool> RevokeTokenAsync(
        IntegrationProvider provider,
        string token,
        CancellationToken cancellationToken = default);

    Task<LinkedInProfileData> FetchLinkedInProfileAsync(
        string accessToken,
        CancellationToken cancellationToken = default);

    Task<GoogleDriveUploadResult?> FindGoogleDriveFileByJobIdAsync(
        string accessToken,
        Guid jobId,
        CancellationToken cancellationToken = default);

    Task<GoogleDriveUploadResult> UploadGoogleDriveFileAsync(
        string accessToken,
        string fileName,
        string contentType,
        byte[] content,
        Guid jobId,
        CancellationToken cancellationToken = default);
}
