using ResumeMaker.Application.DTOs.Request;

namespace ResumeMaker.Application.DTOs.Integrations;

public sealed record AdminIntegrationStatusDto(
    string Provider,
    bool Connected,
    bool Enabled,
    DateTime? ConnectedAt,
    DateTime? LastCheckedAt,
    string Status);

public sealed record UserIntegrationStatusDto(
    string Provider,
    bool Connected,
    bool Enabled,
    DateTime? ConnectedAt,
    string Status);

public sealed record StartOAuthConnectRequest(string? RedirectPath = null);

public sealed record StartOAuthConnectResponse(string AuthorizationUrl);

public sealed record StartOAuthConnectResult(
    string AuthorizationUrl,
    string SessionBindingToken,
    DateTime ExpiresAt);

public sealed record OAuthCallbackResult(
    bool Success,
    string RedirectUrl,
    string ResultStatus,
    string? ErrorCode = null);

public sealed record OAuthTokenExchangeResult(
    string AccessToken,
    string? RefreshToken,
    DateTime ExpiresAt,
    string Scope,
    string SubjectId);

public sealed record LinkedInImportRequest(Guid? ResumeId = null, string? Mode = "preview");

public sealed record LinkedInProfileData(
    string SubjectId,
    string? FullName,
    string? JobTitle,
    string? Email,
    string? Location,
    string? Summary,
    IReadOnlyList<string> Warnings);

public sealed record LinkedInImportResponse(
    string Mode,
    bool Applied,
    Guid? ResumeId,
    GuestPersonalInfoDto PersonalInfo,
    IReadOnlyList<string> AvailableFields,
    IReadOnlyList<string> Warnings);

public sealed record GoogleDriveExportRequest(string Format);

public sealed record GoogleDriveUploadResult(string FileId, string WebViewLink);
