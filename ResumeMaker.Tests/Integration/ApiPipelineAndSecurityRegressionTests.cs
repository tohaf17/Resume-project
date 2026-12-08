using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Application.DTOs.Integrations;
using ResumeMaker.Application.DTOs.Response;
using ResumeMaker.Application.DTOs.Responses;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;
using Xunit;

namespace ResumeMaker.Tests.Integration;

[Trait("Category", "Integration")]
public sealed class ApiPipelineAndSecurityRegressionTests : IAsyncLifetime
{
    private readonly string _blobRoot = Path.Combine(Path.GetTempPath(), $"rm-it-blobs-{Guid.NewGuid():N}");
    private readonly string _sqliteConnString = $"DataSource=rm_it_{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private SqliteConnection _sentinelConnection = null!;
    private ApiFactory _factory = null!;
    private HttpClient _client = null!;
    private readonly Mock<IOAuthProviderClient> _oauthClient = new();

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_blobRoot);
        _sentinelConnection = new SqliteConnection(_sqliteConnString);
        await _sentinelConnection.OpenAsync();

        var initOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_sqliteConnString).Options;
        await using (var initDb = new AppDbContext(initOptions))
        {
            await initDb.Database.EnsureCreatedAsync();
        }

        _oauthClient
            .Setup(p => p.BuildAuthorizationUrl(It.IsAny<IntegrationProvider>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns((IntegrationProvider _, bool _, string state, string _) => $"https://oauth.test/auth?state={state}");
        _oauthClient
            .Setup(p => p.ExchangeCodeAsync(It.IsAny<IntegrationProvider>(), It.IsAny<bool>(), "good-code", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OAuthTokenExchangeResult("secret-access-token", "secret-refresh-token", DateTime.UtcNow.AddHours(1), "openid", "subj-1"));
        _oauthClient
            .Setup(p => p.RevokeTokenAsync(It.IsAny<IntegrationProvider>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        _factory = new ApiFactory(_sqliteConnString, _blobRoot, _oauthClient.Object);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.EnsureCreatedAsync();

            var templateSeedDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            if (!await db.ResumeTemplates.AnyAsync())
            {
                db.ResumeTemplates.AddRange(
                    new ResumeTemplate
                    {
                        Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                        Name = "Мінімалістичний класичний",
                        Slug = "minimalist-classic",
                        Description = "ATS classic template",
                        Category = "IT & Tech",
                        PreviewImageUrl = "/images/templates/minimalist-classic.png",
                        StructureSchemaJson = "{\"columns\":1,\"theme\":\"light\"}",
                        RendererKey = "classic-v1",
                        IsPremium = false,
                        IsActive = true,
                        IsPublished = true,
                        CreatedAt = templateSeedDate,
                        UpdatedAt = templateSeedDate
                    },
                    new ResumeTemplate
                    {
                        Id = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                        Name = "Сучасний двоколонковий",
                        Slug = "modern-two-column",
                        Description = "Modern two column template",
                        Category = "Design & Creative",
                        PreviewImageUrl = "/images/templates/modern-two-column.png",
                        StructureSchemaJson = "{\"columns\":2,\"theme\":\"accent-blue\"}",
                        RendererKey = "modern-two-column-v1",
                        IsPremium = true,
                        IsActive = true,
                        IsPublished = true,
                        CreatedAt = templateSeedDate,
                        UpdatedAt = templateSeedDate
                    });
                await db.SaveChangesAsync();
            }
        }

        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _sentinelConnection.DisposeAsync();
        if (Directory.Exists(_blobRoot))
            Directory.Delete(_blobRoot, recursive: true);
    }

    private async Task<(Guid UserId, string AccessToken, string RefreshToken, Guid SessionId)> SeedAuthenticatedUserAsync(
        UserRole role = UserRole.User,
        bool isDeletionScheduled = false)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var jwt = scope.ServiceProvider.GetRequiredService<IJwtTokenGenerator>();

        var user = new User
        {
            Id = Guid.NewGuid(),
            TelegramUserId = role == UserRole.User ? Random.Shared.NextInt64(100_000, 999_999_999) : null,
            TelegramUsername = role == UserRole.User ? $"user_{Guid.NewGuid():N}"[..14] : null,
            Email = role == UserRole.Admin ? $"admin_{Guid.NewGuid():N}@test.local" : null,
            Role = role,
            IsDeletionScheduled = isDeletionScheduled,
            CreatedAt = DateTime.UtcNow
        };
        db.Users.Add(user);

        var (rawRefresh, refreshHash, expiresAt) = jwt.GenerateRefreshToken();
        var session = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = refreshHash,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = expiresAt
        };
        db.RefreshTokens.Add(session);
        await db.SaveChangesAsync();

        return (user.Id, jwt.GenerateAccessToken(user, session.Id), rawRefresh, session.Id);
    }

    private static HttpRequestMessage Authorized(HttpMethod method, string uri, string token, object? body = null)
    {
        var req = new HttpRequestMessage(method, uri);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
            req.Content = JsonContent.Create(body);
        return req;
    }

    [Fact]
    public async Task HealthAndTemplates_ReturnOkWithTwoSeededTemplates()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/health/ready")).StatusCode);

        var templatesRes = await _client.GetAsync("/api/templates");
        Assert.Equal(HttpStatusCode.OK, templatesRes.StatusCode);
        var templates = await templatesRes.Content.ReadFromJsonAsync<List<TemplateSummaryResponse>>();
        Assert.NotNull(templates);
        Assert.True(templates!.Count >= 2);
    }

    [Fact]
    public async Task AuthZ_RevokedSidSession_IsRejectedImmediately_AndUserCannotAccessAdminEndpoints()
    {
        var (_, userToken, _, sessionId) = await SeedAuthenticatedUserAsync(UserRole.User);

        // User role denied on admin endpoints
        var adminForbidden = await _client.SendAsync(Authorized(HttpMethod.Get, "/api/admin/integrations", userToken));
        Assert.Equal(HttpStatusCode.Forbidden, adminForbidden.StatusCode);
        var logsForbidden = await _client.SendAsync(Authorized(HttpMethod.Get, "/api/admin/logs", userToken));
        Assert.Equal(HttpStatusCode.Forbidden, logsForbidden.StatusCode);

        // Revoke session in DB; OnTokenValidated must fail immediately via sid claim
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tokenEntity = await db.RefreshTokens.SingleAsync(t => t.Id == sessionId);
            tokenEntity.RevokedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        var revokedRes = await _client.SendAsync(Authorized(HttpMethod.Get, "/api/resumes", userToken));
        Assert.Equal(HttpStatusCode.Unauthorized, revokedRes.StatusCode);
    }

    [Fact]
    public async Task FreeResumeColorCustomization_AllowsFreeColorsAndBlocksProColor()
    {
        var (_, userToken, _, _) = await SeedAuthenticatedUserAsync();
        var createRes = await _client.SendAsync(Authorized(HttpMethod.Post, "/api/resumes", userToken, new
        {
            title = "Free CV",
            templateId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")
        }));
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var created = await createRes.Content.ReadFromJsonAsync<CreateResumeResponse>();

        var freeColorRes = await _client.SendAsync(Authorized(
            HttpMethod.Patch,
            $"/api/resumes/{created!.Id}/customization/color",
            userToken,
            new { colorScheme = "emerald" }));
        Assert.Equal(HttpStatusCode.OK, freeColorRes.StatusCode);

        var proColorRes = await _client.SendAsync(Authorized(
            HttpMethod.Patch,
            $"/api/resumes/{created.Id}/customization/color",
            userToken,
            new { colorScheme = "burgundy" }));
        Assert.Equal(HttpStatusCode.Forbidden, proColorRes.StatusCode);
    }

    [Fact]
    public async Task AccountProfile_GetAndUpdate_PersistsFirstLastAndPhone()
    {
        var (_, userToken, _, _) = await SeedAuthenticatedUserAsync();

        var updateRes = await _client.SendAsync(Authorized(HttpMethod.Put, "/api/account/profile", userToken, new
        {
            firstName = "Олена",
            lastName = "Шевченко",
            phoneNumber = "+380501234567"
        }));
        Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);

        var getRes = await _client.SendAsync(Authorized(HttpMethod.Get, "/api/account/profile", userToken));
        Assert.Equal(HttpStatusCode.OK, getRes.StatusCode);
        var body = await getRes.Content.ReadAsStringAsync();
        Assert.Contains("Олена", body);
        Assert.Contains("Шевченко", body);
        Assert.Contains("+380501234567", body);

        var invalidRes = await _client.SendAsync(Authorized(HttpMethod.Put, "/api/account/profile", userToken, new
        {
            firstName = "Олена",
            lastName = "Шевченко",
            phoneNumber = "invalid-phone-###"
        }));
        Assert.Equal(HttpStatusCode.BadRequest, invalidRes.StatusCode);
    }

    [Fact]
    public async Task AdminMagicLogin_AllowsTelegramSeedFlowOnceAndGrantsAdminAccess()
    {
        string rawToken;
        using (var scope = _factory.Services.CreateScope())
        {
            var adminAuth = scope.ServiceProvider.GetRequiredService<IAdminAuthService>();
            var (_, token, error) = await adminAuth.IssueTelegramMagicLinkAsync("test-admin-phrase", 777L, "admin_tg");
            Assert.Null(error);
            rawToken = token!;
        }

        var loginRes = await _client.PostAsJsonAsync("/api/admin/auth/magic-login", new { token = rawToken });
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        var loginPayload = await loginRes.Content.ReadFromJsonAsync<AdminLoginResponse>();
        Assert.NotNull(loginPayload);
        Assert.Equal("Admin", loginPayload!.User.Role);

        // Replay must fail
        var replayRes = await _client.PostAsJsonAsync("/api/admin/auth/magic-login", new { token = rawToken });
        Assert.Equal(HttpStatusCode.Unauthorized, replayRes.StatusCode);

        // Issued token unlocks /api/admin/integrations
        var integrationsRes = await _client.SendAsync(Authorized(HttpMethod.Get, "/api/admin/integrations", loginPayload.AccessToken));
        Assert.Equal(HttpStatusCode.OK, integrationsRes.StatusCode);
    }

    [Fact]
    public async Task GuestAndUserExports_ProduceValidPdfAndDocx_WithSignedDownloadFilenameAndBolaProtection()
    {
        // Guest draft -> update -> export PDF
        var createDraft = await _client.PostAsJsonAsync("/api/guest/resumes", new
        {
            templateId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")
        });
        Assert.Equal(HttpStatusCode.Created, createDraft.StatusCode);
        var setCookie = Assert.Single(createDraft.Headers.GetValues("Set-Cookie"));
        var cookiePair = setCookie.Split(';', 2)[0];
        var draft = await createDraft.Content.ReadFromJsonAsync<CreateGuestResumeResponse>();

        var updateDraftReq = new HttpRequestMessage(HttpMethod.Put, $"/api/guest/resumes/{draft!.Id}");
        updateDraftReq.Headers.Add("Cookie", cookiePair);
        updateDraftReq.Content = JsonContent.Create(new
        {
            content = new
            {
                personalInfo = new { fullName = "Тестовий Гість", email = "guest@example.com" },
                experience = Array.Empty<object>(),
                education = Array.Empty<object>()
            }
        });
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(updateDraftReq)).StatusCode);

        var guestPdfReq = new HttpRequestMessage(HttpMethod.Post, $"/api/guest/resumes/{draft.Id}/export/pdf");
        guestPdfReq.Headers.Add("Cookie", cookiePair);
        guestPdfReq.Content = JsonContent.Create(new { colorScheme = "blue", language = "uk" });
        var guestPdfRes = await _client.SendAsync(guestPdfReq);
        Assert.Equal(HttpStatusCode.OK, guestPdfRes.StatusCode);
        var guestPdfBytes = await guestPdfRes.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF-"u8.ToArray(), guestPdfBytes.Take(5).ToArray());

        // Foreign guest session denied
        var foreignGuestReq = new HttpRequestMessage(HttpMethod.Post, $"/api/guest/resumes/{draft.Id}/export/pdf");
        foreignGuestReq.Headers.Add("Cookie", $"GuestSessionId={Guid.NewGuid()}");
        foreignGuestReq.Content = JsonContent.Create(new { colorScheme = "blue" });
        Assert.Equal(HttpStatusCode.NotFound, (await _client.SendAsync(foreignGuestReq)).StatusCode);

        // User async PDF + DOCX export
        var (_, userAToken, _, _) = await SeedAuthenticatedUserAsync();
        var (_, userBToken, _, _) = await SeedAuthenticatedUserAsync();
        var userResumeRes = await _client.SendAsync(Authorized(HttpMethod.Post, "/api/resumes", userAToken, new
        {
            title = "Backend CV",
            templateId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")
        }));
        var resume = await userResumeRes.Content.ReadFromJsonAsync<CreateResumeResponse>();

        // BOLA: User B cannot read or export User A's resume
        Assert.Equal(HttpStatusCode.NotFound, (await _client.SendAsync(Authorized(HttpMethod.Get, $"/api/resumes/{resume!.Id}", userBToken))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.SendAsync(Authorized(HttpMethod.Post, $"/api/resumes/{resume.Id}/export/pdf", userBToken))).StatusCode);

        var pdfEnqueue = await _client.SendAsync(Authorized(HttpMethod.Post, $"/api/resumes/{resume.Id}/export/pdf", userAToken));
        Assert.Equal(HttpStatusCode.Accepted, pdfEnqueue.StatusCode);
        var pdfJob = await pdfEnqueue.Content.ReadFromJsonAsync<EnqueueExportResponse>();

        var pdfDownloadUrl = await PollUntilCompletedAsync(resume.Id, pdfJob!.JobId, userAToken);
        var downloadedPdf = await _client.GetAsync(pdfDownloadUrl);
        Assert.Equal(HttpStatusCode.OK, downloadedPdf.StatusCode);
        Assert.NotNull(downloadedPdf.Content.Headers.ContentDisposition?.FileNameStar ?? downloadedPdf.Content.Headers.ContentDisposition?.FileName);
        Assert.Equal("%PDF-"u8.ToArray(), (await downloadedPdf.Content.ReadAsByteArrayAsync()).Take(5).ToArray());

        var docxEnqueue = await _client.SendAsync(Authorized(HttpMethod.Post, $"/api/resumes/{resume.Id}/export/docx", userAToken));
        Assert.Equal(HttpStatusCode.Accepted, docxEnqueue.StatusCode);
        var docxJob = await docxEnqueue.Content.ReadFromJsonAsync<EnqueueExportResponse>();
        var docxDownloadUrl = await PollUntilCompletedAsync(resume.Id, docxJob!.JobId, userAToken);
        var docxBytes = await (await _client.GetAsync(docxDownloadUrl)).Content.ReadAsByteArrayAsync();
        using var zip = new ZipArchive(new MemoryStream(docxBytes), ZipArchiveMode.Read);
        Assert.Contains(zip.Entries, e => e.FullName == "word/document.xml");
    }

    [Fact]
    public async Task SecurityRegression_OAuthOpenRedirectReplayAdminIsolationCsvFormulaInjectionAndAccountDeletion()
    {
        var (_, adminToken, _, _) = await SeedAuthenticatedUserAsync(UserRole.Admin);
        var (userId, userToken, _, _) = await SeedAuthenticatedUserAsync(UserRole.User);

        // Open-redirect protection on OAuth connect
        var badRedirect = await _client.SendAsync(Authorized(
            HttpMethod.Post,
            "/api/admin/integrations/linkedin/connect",
            adminToken,
            new { redirectPath = "https://evil.example/phish" }));
        Assert.Equal(HttpStatusCode.BadRequest, badRedirect.StatusCode);

        // Complete admin LinkedIn OAuth connect flow
        var connectRes = await _client.SendAsync(Authorized(HttpMethod.Post, "/api/admin/integrations/linkedin/connect", adminToken));
        Assert.Equal(HttpStatusCode.OK, connectRes.StatusCode);
        var connectJson = await connectRes.Content.ReadFromJsonAsync<StartOAuthConnectResponse>();
        var state = Uri.UnescapeDataString(connectJson!.AuthorizationUrl.Split("state=")[1]);
        var bindingCookie = Assert.Single(connectRes.Headers.GetValues("Set-Cookie")).Split(';', 2)[0];

        var callbackReq = new HttpRequestMessage(HttpMethod.Get, $"/api/admin/integrations/linkedin/callback?code=good-code&state={Uri.EscapeDataString(state)}");
        callbackReq.Headers.Add("Cookie", bindingCookie);
        var callbackRes = await _client.SendAsync(callbackReq);
        Assert.Equal(HttpStatusCode.Redirect, callbackRes.StatusCode);
        Assert.DoesNotContain("secret-access-token", callbackRes.Headers.Location!.ToString());

        // Callback state replay fails
        var replayReq = new HttpRequestMessage(HttpMethod.Get, $"/api/admin/integrations/linkedin/callback?code=good-code&state={Uri.EscapeDataString(state)}");
        replayReq.Headers.Add("Cookie", bindingCookie);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendAsync(replayReq)).StatusCode);

        // Admin token grant is never reused by regular User
        var userImportRes = await _client.SendAsync(Authorized(HttpMethod.Post, "/api/resumes/import/linkedin", userToken, new { mode = "preview" }));
        Assert.Equal(HttpStatusCode.Conflict, userImportRes.StatusCode);
        Assert.Contains("INTEGRATION_RECONNECT_REQUIRED", await userImportRes.Content.ReadAsStringAsync());

        // CSV formula-injection protection on /api/admin/logs/export/csv
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ActivityLogs.Add(new ActivityLog
            {
                Id = Guid.NewGuid(),
                EventId = Guid.NewGuid(),
                EventType = "=cmd|'/C calc'!A0",
                EventData = "{}",
                CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        var csvRes = await _client.SendAsync(Authorized(HttpMethod.Get, "/api/admin/logs/export/csv", adminToken));
        Assert.Equal(HttpStatusCode.OK, csvRes.StatusCode);
        var csv = await csvRes.Content.ReadAsStringAsync();
        Assert.Contains("\"'=cmd|'/C calc'!A0\"", csv);

        // Account Deletion NFR-S-2: blocks mutations after schedule & revokes tokens
        var resumeRes = await _client.SendAsync(Authorized(HttpMethod.Post, "/api/resumes", userToken, new
        {
            title = "To Purge",
            templateId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")
        }));
        var resume = await resumeRes.Content.ReadFromJsonAsync<CreateResumeResponse>();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.IntegrationTokens.Add(new IntegrationToken
            {
                Id = Guid.NewGuid(),
                Provider = IntegrationProvider.LinkedIn,
                UserId = userId,
                AccessTokenEncrypted = "enc",
                ExpiresAt = DateTime.UtcNow.AddHours(1),
                ConnectedAt = DateTime.UtcNow,
                Status = "Active",
                SubjectId = "s"
            });
            await db.SaveChangesAsync();
        }

        var delRes = await _client.SendAsync(Authorized(HttpMethod.Delete, "/api/account", userToken, new { confirmationPhrase = "ВИДАЛИТИ АКАУНТ" }));
        Assert.Equal(HttpStatusCode.Accepted, delRes.StatusCode);

        // JWT sid was immediately revoked -> next call gets 401
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendAsync(Authorized(HttpMethod.Post, "/api/resumes", userToken, new
        {
            title = "Blocked",
            templateId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")
        }))).StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var userEntity = await db.Users.SingleAsync(u => u.Id == userId);
            Assert.True(userEntity.IsDeletionScheduled);
            Assert.All(await db.IntegrationTokens.Where(t => t.UserId == userId).ToListAsync(), t => Assert.Equal("Revoked", t.Status));
            Assert.Null((await db.Resumes.SingleAsync(r => r.Id == resume!.Id)).PublicSlug);
        }
    }

    private async Task<string> PollUntilCompletedAsync(Guid resumeId, Guid jobId, string token)
    {
        for (var i = 0; i < 40; i++)
        {
            var res = await _client.SendAsync(Authorized(HttpMethod.Get, $"/api/resumes/{resumeId}/export/{jobId}/status", token));
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
            var status = doc.GetProperty("status").GetString();
            if (string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase))
                return doc.GetProperty("downloadUrl").GetString()!;

            await Task.Delay(100);
        }

        throw new TimeoutException($"Export job {jobId} did not complete in time.");
    }

    private sealed class ApiFactory(
        string sqliteConnectionString,
        string blobRoot,
        IOAuthProviderClient oauthProviderClient) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Database:ApplyMigrationsOnStartup", "false");
            builder.UseSetting("Jwt:Key", "test-only-jwt-signing-key-minimum-32-chars");
            builder.UseSetting("Jwt:Issuer", "ResumeMaker.Tests");
            builder.UseSetting("Jwt:Audience", "ResumeMaker.Tests");
            builder.UseSetting("Cors:AllowedOrigins:0", "http://localhost:3000");
            builder.UseSetting("BlobStorage:RootPath", blobRoot);
            builder.UseSetting("AdminAccess:AccessPhrase", "test-admin-phrase");
            builder.UseSetting("AdminBootstrap:Email", "bootstrap-admin@test.local");
            builder.UseSetting("AdminBootstrap:Password", "BootAdmin123!");
            builder.UseSetting("TelegramBot:Token", string.Empty);

            builder.ConfigureTestServices(services =>
            {
                var toRemove = services
                    .Where(d => d.ServiceType == typeof(DbContextOptions<AppDbContext>) ||
                                (d.ServiceType.FullName?.Contains("IDbContextOptionsConfiguration", StringComparison.Ordinal) == true &&
                                 d.ServiceType.FullName.Contains("AppDbContext", StringComparison.Ordinal)))
                    .ToList();
                foreach (var descriptor in toRemove)
                    services.Remove(descriptor);

                services.AddDbContext<AppDbContext>(options => options.UseSqlite(sqliteConnectionString));
                services.RemoveAll<IOAuthProviderClient>();
                services.AddSingleton(oauthProviderClient);
            });
        }
    }
}
