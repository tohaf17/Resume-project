namespace ResumeMaker.Application.Options;

public sealed class OAuthIntegrationsOptions
{
    public const string SectionName = "Integrations";

    public string FrontendBaseUrl { get; set; } = "http://localhost:3000";
    public int StateTtlMinutes { get; set; } = 10;
    public string[] AllowedRedirectPaths { get; set; } =
    [
        "/admin/integrations",
        "/dashboard/integrations",
        "/editor",
        "/dashboard"
    ];

    public OAuthProviderOptions LinkedIn { get; set; } = new()
    {
        AuthorizationEndpoint = "https://www.linkedin.com/oauth/v2/authorization",
        TokenEndpoint = "https://www.linkedin.com/oauth/v2/accessToken",
        RevokeEndpoint = "https://www.linkedin.com/oauth/v2/revoke",
        ProfileEndpoint = "https://api.linkedin.com/v2/userinfo",
        CallbackUrl = "https://localhost:5001/api/admin/integrations/linkedin/callback",
        UserCallbackUrl = "https://localhost:5001/api/integrations/linkedin/callback",
        Scopes = "openid profile email"
    };

    public OAuthProviderOptions GoogleDrive { get; set; } = new()
    {
        AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth",
        TokenEndpoint = "https://oauth2.googleapis.com/token",
        RevokeEndpoint = "https://oauth2.googleapis.com/revoke",
        DriveFilesEndpoint = "https://www.googleapis.com/drive/v3/files",
        DriveUploadEndpoint = "https://www.googleapis.com/upload/drive/v3/files",
        CallbackUrl = "https://localhost:5001/api/admin/integrations/google-drive/callback",
        UserCallbackUrl = "https://localhost:5001/api/integrations/google-drive/callback",
        Scopes = "https://www.googleapis.com/auth/drive.file"
    };
}

public sealed class OAuthProviderOptions
{
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string AuthorizationEndpoint { get; set; } = string.Empty;
    public string TokenEndpoint { get; set; } = string.Empty;
    public string RevokeEndpoint { get; set; } = string.Empty;
    public string ProfileEndpoint { get; set; } = string.Empty;
    public string DriveFilesEndpoint { get; set; } = string.Empty;
    public string DriveUploadEndpoint { get; set; } = string.Empty;
    public string CallbackUrl { get; set; } = string.Empty;
    public string UserCallbackUrl { get; set; } = string.Empty;
    public string Scopes { get; set; } = string.Empty;
}
