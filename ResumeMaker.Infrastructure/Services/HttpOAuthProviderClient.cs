using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ResumeMaker.Application.DTOs.Integrations;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Enums;

namespace ResumeMaker.Infrastructure.Services;

public sealed class HttpOAuthProviderClient(
    HttpClient httpClient,
    IOptions<OAuthIntegrationsOptions> options,
    TimeProvider timeProvider) : IOAuthProviderClient
{
    private readonly OAuthIntegrationsOptions _options = options.Value;

    public string BuildAuthorizationUrl(
        IntegrationProvider provider,
        bool isAdmin,
        string state,
        string codeChallenge)
    {
        var cfg = GetProviderOptions(provider);
        var redirectUri = isAdmin ? cfg.CallbackUrl : cfg.UserCallbackUrl;

        var query = new List<string>
        {
            $"response_type=code",
            $"client_id={Uri.EscapeDataString(cfg.ClientId)}",
            $"redirect_uri={Uri.EscapeDataString(redirectUri)}",
            $"scope={Uri.EscapeDataString(cfg.Scopes)}",
            $"state={Uri.EscapeDataString(state)}",
            $"code_challenge={Uri.EscapeDataString(codeChallenge)}",
            $"code_challenge_method=S256"
        };

        if (provider == IntegrationProvider.GoogleDrive)
        {
            query.Add("access_type=offline");
            query.Add("include_granted_scopes=true");
            query.Add("prompt=consent");
        }

        var separator = cfg.AuthorizationEndpoint.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return $"{cfg.AuthorizationEndpoint}{separator}{string.Join("&", query)}";
    }

    public Task<OAuthTokenExchangeResult> ExchangeCodeAsync(
        IntegrationProvider provider,
        bool isAdmin,
        string code,
        string codeVerifier,
        CancellationToken cancellationToken = default)
    {
        var cfg = GetProviderOptions(provider);
        var redirectUri = isAdmin ? cfg.CallbackUrl : cfg.UserCallbackUrl;
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["client_id"] = cfg.ClientId,
            ["client_secret"] = cfg.ClientSecret,
            ["code_verifier"] = codeVerifier
        };

        return RequestTokenAsync(provider, cfg, form, isRefresh: false, cancellationToken);
    }

    public Task<OAuthTokenExchangeResult> RefreshAccessTokenAsync(
        IntegrationProvider provider,
        string refreshToken,
        CancellationToken cancellationToken = default)
    {
        var cfg = GetProviderOptions(provider);
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = cfg.ClientId,
            ["client_secret"] = cfg.ClientSecret
        };

        return RequestTokenAsync(provider, cfg, form, isRefresh: true, cancellationToken);
    }

    public async Task<bool> RevokeTokenAsync(
        IntegrationProvider provider,
        string token,
        CancellationToken cancellationToken = default)
    {
        var cfg = GetProviderOptions(provider);
        if (string.IsNullOrWhiteSpace(cfg.RevokeEndpoint) || string.IsNullOrWhiteSpace(token))
            return false;

        try
        {
            var form = new Dictionary<string, string> { ["token"] = token };
            if (provider == IntegrationProvider.LinkedIn)
            {
                form["client_id"] = cfg.ClientId;
                form["client_secret"] = cfg.ClientSecret;
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, cfg.RevokeEndpoint)
            {
                Content = new FormUrlEncodedContent(form)
            };
            using var response = await httpClient.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    public async Task<LinkedInProfileData> FetchLinkedInProfileAsync(
        string accessToken,
        CancellationToken cancellationToken = default)
    {
        var cfg = GetProviderOptions(IntegrationProvider.LinkedIn);
        using var request = new HttpRequestMessage(HttpMethod.Get, cfg.ProfileEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await SendWithTranslationAsync(request, IntegrationProvider.LinkedIn, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (response.StatusCode is HttpStatusCode.Unauthorized)
            throw new OAuthInvalidGrantException("LinkedIn access token rejected.");

        if (!response.IsSuccessStatusCode)
            throw BuildProviderFailure(IntegrationProvider.LinkedIn, response);

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        var subjectId = ReadString(root, "sub") ?? ReadString(root, "id") ?? string.Empty;
        var given = ReadString(root, "given_name") ?? ReadString(root, "localizedFirstName");
        var family = ReadString(root, "family_name") ?? ReadString(root, "localizedLastName");
        var fullName = ReadString(root, "name")
            ?? string.Join(" ", new[] { given, family }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim();
        var jobTitle = ReadString(root, "headline") ?? ReadString(root, "job_title");
        var email = ReadString(root, "email");
        var location = ReadLocation(root);
        var summary = ReadString(root, "summary");

        var warnings = new List<string>();
        if (!root.TryGetProperty("positions", out _) && !root.TryGetProperty("experience", out _))
            warnings.Add("EXPERIENCE_SCOPE_UNAVAILABLE");
        if (!root.TryGetProperty("educations", out _) && !root.TryGetProperty("education", out _))
            warnings.Add("EDUCATION_SCOPE_UNAVAILABLE");

        return new LinkedInProfileData(
            subjectId,
            string.IsNullOrWhiteSpace(fullName) ? null : fullName,
            jobTitle,
            email,
            location,
            summary,
            warnings);
    }

    public async Task<GoogleDriveUploadResult?> FindGoogleDriveFileByJobIdAsync(
        string accessToken,
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        var cfg = GetProviderOptions(IntegrationProvider.GoogleDrive);
        var q = $"appProperties has {{ key='resumeMakerJobId' and value='{jobId:D}' }} and trashed = false";
        var uri = $"{cfg.DriveFilesEndpoint}?q={Uri.EscapeDataString(q)}&fields=files(id,webViewLink)&pageSize=1";

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await SendWithTranslationAsync(request, IntegrationProvider.GoogleDrive, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new OAuthInvalidGrantException("Google Drive access token rejected.");
        if (!response.IsSuccessStatusCode)
            throw BuildProviderFailure(IntegrationProvider.GoogleDrive, response);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("files", out var files) ||
            files.ValueKind != JsonValueKind.Array ||
            files.GetArrayLength() == 0)
        {
            return null;
        }

        var file = files[0];
        var id = ReadString(file, "id");
        if (string.IsNullOrWhiteSpace(id))
            return null;

        var link = ReadString(file, "webViewLink") ?? $"https://drive.google.com/file/d/{id}/view";
        return new GoogleDriveUploadResult(id, link);
    }

    public async Task<GoogleDriveUploadResult> UploadGoogleDriveFileAsync(
        string accessToken,
        string fileName,
        string contentType,
        byte[] content,
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        var cfg = GetProviderOptions(IntegrationProvider.GoogleDrive);
        var uploadUrl = $"{cfg.DriveUploadEndpoint}?uploadType=multipart&fields=id,webViewLink";

        using var multipart = new MultipartContent("related");
        var metadata = JsonSerializer.Serialize(new
        {
            name = fileName,
            appProperties = new Dictionary<string, string>
            {
                ["resumeMakerJobId"] = jobId.ToString("D")
            }
        });
        multipart.Add(new StringContent(metadata, Encoding.UTF8, "application/json"));

        var fileContent = new ByteArrayContent(content);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        multipart.Add(fileContent);

        using var request = new HttpRequestMessage(HttpMethod.Post, uploadUrl)
        {
            Content = multipart
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await SendWithTranslationAsync(request, IntegrationProvider.GoogleDrive, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new OAuthInvalidGrantException("Google Drive access token rejected.");
        if (!response.IsSuccessStatusCode)
            throw BuildProviderFailure(IntegrationProvider.GoogleDrive, response);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        using var doc = JsonDocument.Parse(body);
        var id = ReadString(doc.RootElement, "id");
        if (string.IsNullOrWhiteSpace(id))
            throw new IntegrationUnavailableException("PROVIDER_INVALID_RESPONSE", "Google Drive did not return a file id.", 502);

        var link = ReadString(doc.RootElement, "webViewLink") ?? $"https://drive.google.com/file/d/{id}/view";
        return new GoogleDriveUploadResult(id, link);
    }

    private async Task<OAuthTokenExchangeResult> RequestTokenAsync(
        IntegrationProvider provider,
        OAuthProviderOptions cfg,
        Dictionary<string, string> form,
        bool isRefresh,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, cfg.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(form)
        };

        using var response = await SendWithTranslationAsync(request, provider, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            if (isRefresh && IsInvalidGrantError(response.StatusCode, body))
                throw new OAuthInvalidGrantException("Refresh token is invalid or revoked.");

            throw BuildProviderFailure(provider, response);
        }

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var accessToken = ReadString(root, "access_token");
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new IntegrationUnavailableException("PROVIDER_INVALID_RESPONSE", "OAuth token endpoint returned no access_token.", 502);

        var refreshToken = ReadString(root, "refresh_token");
        var scope = ReadString(root, "scope") ?? cfg.Scopes;
        var expiresIn = root.TryGetProperty("expires_in", out var expEl) && expEl.TryGetInt32(out var secs) && secs > 0
            ? secs
            : 3600;
        var subject = ReadString(root, "sub") ?? TryExtractSubFromIdToken(ReadString(root, "id_token")) ?? "oauth-subject";
        var expiresAt = timeProvider.GetUtcNow().UtcDateTime.AddSeconds(expiresIn);

        return new OAuthTokenExchangeResult(accessToken, refreshToken, expiresAt, scope, subject);
    }

    private async Task<HttpResponseMessage> SendWithTranslationAsync(
        HttpRequestMessage request,
        IntegrationProvider provider,
        CancellationToken cancellationToken)
    {
        try
        {
            return await httpClient.SendAsync(request, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IntegrationUnavailableException(
                "PROVIDER_TIMEOUT",
                $"{provider} provider request timed out.",
                503);
        }
        catch (HttpRequestException)
        {
            throw new IntegrationUnavailableException(
                "PROVIDER_UNAVAILABLE",
                $"{provider} provider is unreachable.",
                503);
        }
    }

    private OAuthProviderOptions GetProviderOptions(IntegrationProvider provider) => provider switch
    {
        IntegrationProvider.LinkedIn => _options.LinkedIn,
        IntegrationProvider.GoogleDrive => _options.GoogleDrive,
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null)
    };

    private static IntegrationUnavailableException BuildProviderFailure(
        IntegrationProvider provider,
        HttpResponseMessage response)
    {
        var code = (int)response.StatusCode;
        if (code == 429)
        {
            int? retryAfter = response.Headers.RetryAfter?.Delta is { } delta
                ? Math.Max(1, (int)Math.Ceiling(delta.TotalSeconds))
                : null;
            return new IntegrationUnavailableException(
                "PROVIDER_RATE_LIMITED",
                $"{provider} rate limit exceeded.",
                429,
                retryAfter);
        }

        var statusCode = code is >= 500 or 408 ? code : 502;
        return new IntegrationUnavailableException(
            "PROVIDER_ERROR",
            $"{provider} provider returned HTTP {code}.",
            statusCode == 503 ? 503 : 502);
    }

    private static bool IsInvalidGrantError(HttpStatusCode statusCode, string body)
    {
        if (statusCode == HttpStatusCode.Unauthorized)
            return true;
        if (statusCode != HttpStatusCode.BadRequest || string.IsNullOrWhiteSpace(body))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(body);
            var err = ReadString(doc.RootElement, "error");
            return string.Equals(err, "invalid_grant", StringComparison.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return body.Contains("invalid_grant", StringComparison.OrdinalIgnoreCase);
        }
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static string? ReadLocation(JsonElement root)
    {
        var direct = ReadString(root, "location") ?? ReadString(root, "locale");
        if (!string.IsNullOrWhiteSpace(direct))
            return direct;

        if (root.TryGetProperty("address", out var addr) && addr.ValueKind == JsonValueKind.Object)
        {
            return string.Join(", ",
                new[] { ReadString(addr, "locality"), ReadString(addr, "country") }
                    .Where(x => !string.IsNullOrWhiteSpace(x)));
        }

        return null;
    }

    private static string? TryExtractSubFromIdToken(string? jwt)
    {
        if (string.IsNullOrWhiteSpace(jwt))
            return null;
        var parts = jwt.Split('.');
        if (parts.Length < 2)
            return null;
        try
        {
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
            var bytes = Convert.FromBase64String(payload);
            using var doc = JsonDocument.Parse(bytes);
            return ReadString(doc.RootElement, "sub");
        }
        catch
        {
            return null;
        }
    }
}
