using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Moq;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Services;
using ResumeMaker.Tests.Support;
using Xunit;

namespace ResumeMaker.Tests.Contract;

[Trait("Category", "Contract")]
public sealed class OAuthProviderContractTests
{
    private readonly RecordingHttpHandler _handler = new();
    private readonly MutableTimeProvider _time = new();
    private readonly OAuthIntegrationsOptions _options = new();
    private readonly HttpOAuthProviderClient _client;

    public OAuthProviderContractTests()
    {
        _options.LinkedIn.ClientId = "linkedin-client-id";
        _options.LinkedIn.ClientSecret = "dummy-linkedin-secret-for-tests";
        _options.GoogleDrive.ClientId = "google-client-id";
        _options.GoogleDrive.ClientSecret = "dummy-google-secret-for-tests";
        _client = new HttpOAuthProviderClient(new HttpClient(_handler), Options.Create(_options), _time);
    }

    [Fact]
    public void BuildAuthorizationUrl_LinkedIn_UsesPkceS256AndAdminCallback()
    {
        var url = _client.BuildAuthorizationUrl(IntegrationProvider.LinkedIn, isAdmin: true, "state-123", "challenge-abc");

        Assert.StartsWith("https://www.linkedin.com/oauth/v2/authorization?", url);
        Assert.Contains("response_type=code", url);
        Assert.Contains("client_id=linkedin-client-id", url);
        Assert.Contains("state=state-123", url);
        Assert.Contains("code_challenge=challenge-abc", url);
        Assert.Contains("code_challenge_method=S256", url);
        Assert.Contains(Uri.EscapeDataString(_options.LinkedIn.CallbackUrl), url);
        Assert.DoesNotContain("access_type", url);
        Assert.DoesNotContain(_options.LinkedIn.ClientSecret, url);
    }

    [Fact]
    public void BuildAuthorizationUrl_GoogleDrive_RequestsOfflineAccessWithMinimalScopeAndUserCallback()
    {
        var url = _client.BuildAuthorizationUrl(IntegrationProvider.GoogleDrive, isAdmin: false, "s", "c");

        Assert.Contains("access_type=offline", url);
        Assert.Contains("prompt=consent", url);
        Assert.Contains(Uri.EscapeDataString("https://www.googleapis.com/auth/drive.file"), url);
        Assert.Contains(Uri.EscapeDataString(_options.GoogleDrive.UserCallbackUrl), url);
    }

    [Fact]
    public async Task ExchangeCode_PostsFormWithVerifierAndParsesTokenResponse()
    {
        _handler.Enqueue(HttpStatusCode.OK, """{"access_token":"at-1","refresh_token":"rt-1","expires_in":120,"scope":"openid profile","sub":"member-1"}""");

        var result = await _client.ExchangeCodeAsync(IntegrationProvider.LinkedIn, true, "auth-code", "verifier-xyz");

        var request = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(_options.LinkedIn.TokenEndpoint, request.Uri.ToString());
        Assert.Equal("application/x-www-form-urlencoded", request.ContentType);
        Assert.Contains("grant_type=authorization_code", request.Body);
        Assert.Contains("code=auth-code", request.Body);
        Assert.Contains("code_verifier=verifier-xyz", request.Body);
        Assert.Contains("redirect_uri=" + Uri.EscapeDataString(_options.LinkedIn.CallbackUrl), request.Body);

        Assert.Equal("at-1", result.AccessToken);
        Assert.Equal("rt-1", result.RefreshToken);
        Assert.Equal("member-1", result.SubjectId);
        Assert.Equal(_time.GetUtcNow().UtcDateTime.AddSeconds(120), result.ExpiresAt);
    }

    [Fact]
    public async Task ExchangeCode_ExtractsSubjectFromIdToken_AndDefaultsExpiry()
    {
        var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes("""{"sub":"google-user-7"}""")).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        _handler.Enqueue(HttpStatusCode.OK, $$"""{"access_token":"at","id_token":"h.{{payload}}.s"}""");

        var result = await _client.ExchangeCodeAsync(IntegrationProvider.GoogleDrive, false, "c", "v");

        Assert.Equal("google-user-7", result.SubjectId);
        Assert.Null(result.RefreshToken);
        Assert.Equal(_options.GoogleDrive.Scopes, result.Scope);
        Assert.Equal(_time.GetUtcNow().UtcDateTime.AddSeconds(3600), result.ExpiresAt);
    }

    [Fact]
    public async Task ExchangeCode_InvalidCode_ThrowsProviderErrorWithoutLeakingSecrets()
    {
        _handler.Enqueue(HttpStatusCode.BadRequest, """{"error":"invalid_request"}""");

        var ex = await Assert.ThrowsAsync<IntegrationUnavailableException>(() =>
            _client.ExchangeCodeAsync(IntegrationProvider.LinkedIn, true, "bad", "v"));

        Assert.Equal("PROVIDER_ERROR", ex.ErrorCode);
        Assert.Equal(502, ex.StatusCode);
        Assert.DoesNotContain("secret", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ExchangeCode_MissingAccessToken_ThrowsInvalidResponse()
    {
        _handler.Enqueue(HttpStatusCode.OK, """{"token_type":"bearer"}""");

        var ex = await Assert.ThrowsAsync<IntegrationUnavailableException>(() =>
            _client.ExchangeCodeAsync(IntegrationProvider.LinkedIn, true, "c", "v"));
        Assert.Equal("PROVIDER_INVALID_RESPONSE", ex.ErrorCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""")]
    [InlineData(HttpStatusCode.Unauthorized, "{}")]
    [InlineData(HttpStatusCode.BadRequest, "invalid_grant: token revoked")]
    public async Task Refresh_InvalidGrant_ThrowsOAuthInvalidGrant(HttpStatusCode status, string body)
    {
        _handler.Enqueue(status, body);

        await Assert.ThrowsAsync<OAuthInvalidGrantException>(() =>
            _client.RefreshAccessTokenAsync(IntegrationProvider.GoogleDrive, "old-refresh"));

        Assert.Contains("grant_type=refresh_token", _handler.Requests[0].Body);
        Assert.Contains("refresh_token=old-refresh", _handler.Requests[0].Body);
    }

    [Fact]
    public async Task Refresh_RateLimited_SurfacesRetryAfter()
    {
        _handler.Enqueue(HttpStatusCode.TooManyRequests, "{}", configure: r => r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30)));

        var ex = await Assert.ThrowsAsync<IntegrationUnavailableException>(() =>
            _client.RefreshAccessTokenAsync(IntegrationProvider.GoogleDrive, "r"));

        Assert.Equal(429, ex.StatusCode);
        Assert.Equal("PROVIDER_RATE_LIMITED", ex.ErrorCode);
        Assert.Equal(30, ex.RetryAfterSeconds);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, 502)]
    [InlineData(HttpStatusCode.ServiceUnavailable, 503)]
    [InlineData(HttpStatusCode.InternalServerError, 502)]
    public async Task ProviderServerErrors_MapToGatewayStatuses(HttpStatusCode status, int expected)
    {
        _handler.Enqueue(status);

        var ex = await Assert.ThrowsAsync<IntegrationUnavailableException>(() =>
            _client.FetchLinkedInProfileAsync("at"));
        Assert.Equal(expected, ex.StatusCode);
    }

    [Fact]
    public async Task Timeout_IsTranslatedToProviderTimeout()
    {
        _handler.EnqueueException(new TaskCanceledException("timeout"));

        var ex = await Assert.ThrowsAsync<IntegrationUnavailableException>(() =>
            _client.FetchLinkedInProfileAsync("at"));
        Assert.Equal("PROVIDER_TIMEOUT", ex.ErrorCode);
        Assert.Equal(503, ex.StatusCode);
    }

    [Fact]
    public async Task NetworkFailure_IsTranslatedToProviderUnavailable()
    {
        _handler.EnqueueException(new HttpRequestException("dns"));

        var ex = await Assert.ThrowsAsync<IntegrationUnavailableException>(() =>
            _client.FindGoogleDriveFileByJobIdAsync("at", Guid.NewGuid()));
        Assert.Equal("PROVIDER_UNAVAILABLE", ex.ErrorCode);
    }

    [Fact]
    public async Task FetchLinkedInProfile_MapsLimitedFieldsAndWarnsAboutUnavailableScopes()
    {
        _handler.Enqueue(HttpStatusCode.OK, """{"sub":"m-1","given_name":"Ivan","family_name":"Tukalo","email":"ivan@example.com","locale":"uk_UA"}""");

        var profile = await _client.FetchLinkedInProfileAsync("access-1");

        var request = Assert.Single(_handler.Requests);
        Assert.Equal("Bearer access-1", request.Authorization);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("m-1", profile.SubjectId);
        Assert.Equal("Ivan Tukalo", profile.FullName);
        Assert.Equal("ivan@example.com", profile.Email);
        Assert.Equal("uk_UA", profile.Location);
        Assert.Contains("EXPERIENCE_SCOPE_UNAVAILABLE", profile.Warnings);
        Assert.Contains("EDUCATION_SCOPE_UNAVAILABLE", profile.Warnings);
    }

    [Fact]
    public async Task FetchLinkedInProfile_WithExtendedFields_HasNoWarnings()
    {
        _handler.Enqueue(HttpStatusCode.OK, """{"id":"m-2","name":"Full Name","headline":"Engineer","address":{"locality":"Kyiv","country":"UA"},"positions":[],"educations":[]}""");

        var profile = await _client.FetchLinkedInProfileAsync("a");

        Assert.Equal("Full Name", profile.FullName);
        Assert.Equal("Engineer", profile.JobTitle);
        Assert.Equal("Kyiv, UA", profile.Location);
        Assert.Empty(profile.Warnings);
    }

    [Fact]
    public async Task FetchLinkedInProfile_RejectedToken_ThrowsInvalidGrant()
    {
        _handler.Enqueue(HttpStatusCode.Unauthorized);
        await Assert.ThrowsAsync<OAuthInvalidGrantException>(() => _client.FetchLinkedInProfileAsync("expired"));
    }

    [Fact]
    public async Task FindDriveFile_QueriesByJobIdAppProperty()
    {
        var jobId = Guid.NewGuid();
        _handler.Enqueue(HttpStatusCode.OK, """{"files":[{"id":"file-9","webViewLink":"https://drive.google.com/file/d/file-9/view"}]}""");

        var found = await _client.FindGoogleDriveFileByJobIdAsync("at", jobId);

        Assert.NotNull(found);
        Assert.Equal("file-9", found!.FileId);
        var query = Uri.UnescapeDataString(_handler.Requests[0].Uri.Query);
        Assert.Contains("resumeMakerJobId", query);
        Assert.Contains(jobId.ToString("D"), query);
    }

    [Theory]
    [InlineData("""{"files":[]}""")]
    [InlineData("""{"files":[{"name":"no-id"}]}""")]
    [InlineData("{}")]
    public async Task FindDriveFile_NoMatch_ReturnsNull(string body)
    {
        _handler.Enqueue(HttpStatusCode.OK, body);
        Assert.Null(await _client.FindGoogleDriveFileByJobIdAsync("at", Guid.NewGuid()));
    }

    [Fact]
    public async Task UploadDriveFile_SendsMultipartWithJobIdMetadataAndBearerToken()
    {
        var jobId = Guid.NewGuid();
        _handler.Enqueue(HttpStatusCode.OK, """{"id":"new-file"}""");

        var uploaded = await _client.UploadGoogleDriveFileAsync("drive-at", "CV.pdf", "application/pdf", "%PDF-1.7"u8.ToArray(), jobId);

        var request = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Contains("uploadType=multipart", request.Uri.Query);
        Assert.Equal("Bearer drive-at", request.Authorization);
        Assert.Equal("multipart/related", request.ContentType);
        Assert.Contains("\"name\":\"CV.pdf\"", request.Body);
        Assert.Contains(jobId.ToString("D"), request.Body);
        Assert.DoesNotContain("anyone", request.Body);
        Assert.Equal("new-file", uploaded.FileId);
        Assert.Equal("https://drive.google.com/file/d/new-file/view", uploaded.WebViewLink);
    }

    [Fact]
    public async Task UploadDriveFile_MissingId_ThrowsInvalidResponse()
    {
        _handler.Enqueue(HttpStatusCode.OK, "{}");
        var ex = await Assert.ThrowsAsync<IntegrationUnavailableException>(() =>
            _client.UploadGoogleDriveFileAsync("at", "a.pdf", "application/pdf", [1], Guid.NewGuid()));
        Assert.Equal("PROVIDER_INVALID_RESPONSE", ex.ErrorCode);
    }

    [Fact]
    public async Task UploadDriveFile_Unauthorized_ThrowsInvalidGrant()
    {
        _handler.Enqueue(HttpStatusCode.Unauthorized);
        await Assert.ThrowsAsync<OAuthInvalidGrantException>(() =>
            _client.UploadGoogleDriveFileAsync("at", "a.pdf", "application/pdf", [1], Guid.NewGuid()));
    }

    [Fact]
    public async Task Revoke_Success_And_FailureAreReportedWithoutThrowing()
    {
        _handler.Enqueue(HttpStatusCode.OK);
        _handler.Enqueue(HttpStatusCode.InternalServerError);
        _handler.EnqueueException(new HttpRequestException("down"));

        Assert.True(await _client.RevokeTokenAsync(IntegrationProvider.LinkedIn, "t1"));
        Assert.False(await _client.RevokeTokenAsync(IntegrationProvider.GoogleDrive, "t2"));
        Assert.False(await _client.RevokeTokenAsync(IntegrationProvider.GoogleDrive, "t3"));
        Assert.False(await _client.RevokeTokenAsync(IntegrationProvider.GoogleDrive, ""));

        Assert.Contains("client_secret", _handler.Requests[0].Body);
        Assert.DoesNotContain("client_secret", _handler.Requests[1].Body);
        Assert.Equal(3, _handler.Requests.Count);
    }
}

[Trait("Category", "Contract")]
public sealed class StripeWebhookContractTests
{
    private const string SigningKey = "dummy-webhook-signing-key-for-tests";

    private static (PaymentService Service, MutableTimeProvider Time) Create()
    {
        var time = new MutableTimeProvider();
        var service = new PaymentService(
            TestDb.CreateInMemory(),
            Mock.Of<IPaymentProvider>(),
            Mock.Of<IEntitlementService>(),
            Options.Create(new StripeOptions { WebhookSecret = SigningKey, WebhookToleranceSeconds = 300 }),
            time);
        return (service, time);
    }

    private static string Sign(string body, long timestamp, string key = SigningKey)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        var sig = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{body}"))).ToLowerInvariant();
        return $"t={timestamp},v1={sig}";
    }

    [Fact]
    public async Task Webhook_MissingSignature_IsRejected()
    {
        var (service, _) = Create();
        Assert.False(await service.ProcessWebhookAsync("{}", string.Empty));
    }

    [Fact]
    public async Task Webhook_SignatureWithWrongKey_IsRejected()
    {
        var (service, time) = Create();
        const string body = """{"id":"evt_1","type":"checkout.session.completed"}""";
        Assert.False(await service.ProcessWebhookAsync(body, Sign(body, time.GetUtcNow().ToUnixTimeSeconds(), "another-key")));
    }

    [Fact]
    public async Task Webhook_ReplayOutsideToleranceWindow_IsRejectedUsingInjectedClock()
    {
        var (service, time) = Create();
        const string body = """{"id":"evt_2","type":"checkout.session.completed"}""";
        var signedAt = time.GetUtcNow().ToUnixTimeSeconds();
        time.Advance(TimeSpan.FromMinutes(10));

        Assert.False(await service.ProcessWebhookAsync(body, Sign(body, signedAt)));
    }

    [Fact]
    public async Task Webhook_TamperedBody_IsRejected()
    {
        var (service, time) = Create();
        const string body = """{"id":"evt_3","type":"checkout.session.completed"}""";
        var header = Sign(body, time.GetUtcNow().ToUnixTimeSeconds());
        Assert.False(await service.ProcessWebhookAsync(body.Replace("evt_3", "evt_4"), header));
    }
}
