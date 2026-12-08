using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Resume_Maker.Controllers;
using ResumeMaker.Application.DTOs;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.Interfaces.Repositories;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Repositories;
using ResumeMaker.Infrastructure.Services;
using ResumeMaker.Tests.Support;
using Xunit;

namespace ResumeMaker.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class AdminMagicLinkProfileAndPdfTests
{
    private static readonly byte[] SamplePngBytes = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    [Fact]
    public async Task AdminMagicLink_IssueAndRedeem_CreatesAdminSessionOnceAndRejectsReplayOrExpiry()
    {
        using var db = TestDb.CreateInMemory();
        var time = new MutableTimeProvider();
        var repo = new UserRepository(db);
        var jwt = new JwtTokenGenerator(Options.Create(new JwtOptions
        {
            Issuer = "Test",
            Audience = "Test",
            Key = "test-only-jwt-signing-key-minimum-32-chars",
            AccessTokenExpirationMinutes = 15,
            RefreshTokenExpirationDays = 30
        }), time);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Frontend:BaseUrl"] = "https://front.example" })
            .Build();
        var adminService = new AdminAuthService(
            repo,
            new BcryptPasswordHasher(),
            jwt,
            time,
            db,
            Options.Create(new AdminAccessOptions { AccessPhrase = "seed-2026", LinkTtlMinutes = 10 }),
            config);

        var bad = await adminService.IssueTelegramMagicLinkAsync("wrong-seed", 101L, "adm");
        Assert.Null(bad.LoginUrl);
        Assert.NotNull(bad.Error);

        var issued = await adminService.IssueTelegramMagicLinkAsync("seed-2026", 101L, "adm");
        Assert.Null(issued.Error);
        Assert.StartsWith("https://front.example/admin/login?magicToken=", issued.LoginUrl);
        Assert.False(string.IsNullOrWhiteSpace(issued.Token));

        var redeemed = await adminService.RedeemMagicLinkAsync(issued.Token);
        Assert.Null(redeemed.Error);
        Assert.NotNull(redeemed.Response);
        Assert.Equal("Admin", redeemed.Response!.User.Role);

        // Single-use replay rejected
        var replay = await adminService.RedeemMagicLinkAsync(issued.Token);
        Assert.Null(replay.Response);

        // Expired token rejected
        var second = await adminService.IssueTelegramMagicLinkAsync("seed-2026", 101L, "adm");
        time.Advance(TimeSpan.FromMinutes(11));
        var expired = await adminService.RedeemMagicLinkAsync(second.Token);
        Assert.Null(expired.Response);
    }

    [Fact]
    public async Task TelegramBotWorker_AdminCommand_HandlesPromptAndValidSeed()
    {
        var sender = new Mock<ITelegramMessageSender>();
        var adminAuth = new Mock<IAdminAuthService>();
        adminAuth.Setup(a => a.IssueTelegramMagicLinkAsync("my-seed", 555L, "ivan", It.IsAny<CancellationToken>()))
            .ReturnsAsync(("https://app/admin/login?magicToken=abc", "abc", (string?)null));

        var sp = new Mock<IServiceProvider>();
        sp.Setup(s => s.GetService(typeof(IAdminAuthService))).Returns(adminAuth.Object);
        var scope = new Mock<IServiceScope>();
        scope.SetupGet(s => s.ServiceProvider).Returns(sp.Object);
        var scopeFactory = new Mock<IServiceScopeFactory>();
        scopeFactory.Setup(f => f.CreateScope()).Returns(scope.Object);

        var worker = new TelegramBotWorker(
            Options.Create(new TelegramBotOptions { Username = "bot", Token = string.Empty }),
            scopeFactory.Object,
            NullLogger<TelegramBotWorker>.Instance,
            sender.Object);

        await worker.HandleMessageAsync(555L, "/admin", "ivan");
        sender.Verify(s => s.SendMessageAsync(555L, It.Is<string>(m => m.Contains("/admin <")), It.IsAny<CancellationToken>()), Times.Once);

        await worker.HandleMessageAsync(555L, "/admin my-seed", "ivan");
        sender.Verify(s => s.SendMessageAsync(555L, It.Is<string>(m => m.Contains("magicToken=abc") && m.Contains("abc")), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TelegramBotWorker_AdminCommand_WhenServiceFails_SendsRecoveryMessage()
    {
        var sender = new Mock<ITelegramMessageSender>();
        var adminAuth = new Mock<IAdminAuthService>();
        adminAuth
            .Setup(a => a.IssueTelegramMagicLinkAsync("my-seed", 555L, "ivan", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database unavailable"));

        var provider = new Mock<IServiceProvider>();
        provider.Setup(s => s.GetService(typeof(IAdminAuthService))).Returns(adminAuth.Object);
        var scope = new Mock<IServiceScope>();
        scope.SetupGet(s => s.ServiceProvider).Returns(provider.Object);
        var scopes = new Mock<IServiceScopeFactory>();
        scopes.Setup(f => f.CreateScope()).Returns(scope.Object);

        var worker = new TelegramBotWorker(
            Options.Create(new TelegramBotOptions { Username = "bot", Token = string.Empty }),
            scopes.Object,
            NullLogger<TelegramBotWorker>.Instance,
            sender.Object);

        await worker.HandleMessageAsync(555L, "/admin my-seed", "ivan");

        sender.Verify(s => s.SendMessageAsync(
            555L,
            It.Is<string>(m => m.Contains("Не вдалося створити посилання адміністратора", StringComparison.Ordinal)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AccountProfileService_GetAndUpdate_PersistsNamesPhoneAndValidatesFormat()
    {
        using var db = TestDb.CreateInMemory();
        var userId = Guid.NewGuid();
        db.Users.Add(new User
        {
            Id = userId,
            TelegramUsername = "ivan_dev",
            Role = UserRole.User,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var service = new AccountProfileService(db);

        var (updated, error) = await service.UpdateProfileAsync(
            userId,
            new UpdateAccountProfileRequest("  Іван ", " Петренко  ", "+380 (67) 123-45-67"));

        Assert.Null(error);
        Assert.NotNull(updated);
        Assert.Equal("Іван", updated!.FirstName);
        Assert.Equal("Петренко", updated.LastName);
        Assert.Equal("+380 (67) 123-45-67", updated.PhoneNumber);

        var loaded = await service.GetProfileAsync(userId);
        Assert.Equal("Іван", loaded?.FirstName);

        var (badPhone, phoneError) = await service.UpdateProfileAsync(
            userId,
            new UpdateAccountProfileRequest("Іван", "Петренко", "not-a-phone!!"));
        Assert.Null(badPhone);
        Assert.NotNull(phoneError);

        var controller = new AccountController(
            Mock.Of<IAccountDeletionService>(),
            Mock.Of<IOutputCacheStore>(),
            service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new System.Security.Claims.ClaimsPrincipal(
                        new System.Security.Claims.ClaimsIdentity(
                            [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId.ToString())],
                            "Test"))
                }
            }
        };

        var getRes = Assert.IsType<OkObjectResult>(await controller.GetProfile(CancellationToken.None));
        var dto = Assert.IsType<UserDto>(getRes.Value);
        Assert.Equal("Іван", dto.FirstName);
    }

    [Theory]
    [InlineData("blue")]
    [InlineData("slate")]
    [InlineData("emerald")]
    [InlineData("teal")]
    [InlineData("navy")]
    public async Task ResumeService_UpdateColor_FreeColorsSucceedWithoutProEntitlement(string freeColor)
    {
        using var db = TestDb.CreateInMemory();
        var userId = Guid.NewGuid();
        var templateId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var resumeId = Guid.NewGuid();

        db.ResumeTemplates.Add(new ResumeTemplate
        {
            Id = templateId,
            Name = "Classic",
            Slug = $"classic-{freeColor}",
            Description = "d",
            Category = "IT",
            PreviewImageUrl = "/",
            StructureSchemaJson = "{}",
            RendererKey = "classic-v1",
            IsActive = true,
            IsPublished = true,
            IsPremium = false
        });
        db.Resumes.Add(new Resume
        {
            Id = resumeId,
            UserId = userId,
            TemplateId = templateId,
            Title = "My Free CV",
            ContentJson = "{}",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var entitlements = new Mock<IEntitlementService>();
        entitlements.Setup(e => e.HasFeatureAsync(userId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var resumeService = new ResumeService(
            db,
            Mock.Of<IPhotoCleanupService>(),
            Mock.Of<IBlobStorageService>(),
            entitlements.Object);

        var updated = await resumeService.UpdateColorAsync(userId, resumeId, new UpdateResumeColorRequest { ColorScheme = freeColor });
        Assert.NotNull(updated);
        Assert.Equal(freeColor, updated!.ColorScheme);

        await Assert.ThrowsAsync<FeatureNotAvailableException>(() =>
            resumeService.UpdateColorAsync(userId, resumeId, new UpdateResumeColorRequest { ColorScheme = "burgundy" }));
    }

    [Theory]
    [InlineData("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa", "uk", "blue", "Inter")]
    [InlineData("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb", "en", "burgundy", "Georgia")]
    public async Task PdfResumeDocumentGenerator_ProducesValidPdfForClassicAndModernTemplates(
        string templateId,
        string language,
        string color,
        string font)
    {
        var generator = new PdfResumeDocumentGenerator();
        var snapshot = new ExportSnapshot
        {
            ResumeId = Guid.NewGuid(),
            TemplateId = Guid.Parse(templateId),
            Title = "Іван Петренко",
            ColorScheme = color,
            FontFamily = font,
            Language = language,
            BlocksOrder = """["personalInfo","summary","experience","education","skills","languages","projects","certifications","additionalInfo"]""",
            ContentJson = """
            {
              "personalInfo": {
                "fullName": "Іван Петренко",
                "jobTitle": ".NET Backend Engineer",
                "email": "ivan@example.com",
                "phone": "+380671234567",
                "location": "Київ",
                "website": "https://github.com/ivan"
              },
              "summary": "Розробка надійних бекенд-систем на .NET та PostgreSQL.",
              "experience": [
                {
                  "position": "Backend Developer",
                  "company": "ResumeTech",
                  "startDate": "2023-02",
                  "isCurrent": true,
                  "description": "API, QuestPDF та OAuth інтеграції."
                }
              ],
              "education": [
                {
                  "institution": "КПІ",
                  "degree": "Бакалавр",
                  "fieldOfStudy": "Інженерія ПЗ",
                  "startDate": "2020-09-01",
                  "endDate": "2024-06-30"
                }
              ],
              "skills": ["C#", ".NET 10", "PostgreSQL"],
              "languages": [{"name": "Українська", "level": "C2"}],
              "projects": [{"name": "Resume Builder", "url": "https://example.com", "description": "SaaS редактор резюме"}],
              "certifications": ["Microsoft Azure Fundamentals"],
              "additionalInfo": "Готовий до віддаленої роботи."
            }
            """
        };

        await using var photoStream = new MemoryStream(SamplePngBytes);
        var pdfBytes = await generator.GenerateAsync(snapshot, photoStream);

        Assert.NotNull(pdfBytes);
        Assert.True(pdfBytes.Length > 500);
        Assert.Equal("%PDF-"u8.ToArray(), pdfBytes.Take(5).ToArray());
    }

    [Fact]
    public async Task DocxResumeGenerator_RespectsBlocksOrderAndOmitsRawIdsAndPersonalInfoLabel()
    {
        var generator = new DocxResumeGenerator(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        var snapshot = new ExportSnapshot
        {
            ResumeId = Guid.NewGuid(),
            TemplateId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            Title = "Моє резюме",
            ColorScheme = "blue",
            FontFamily = "Inter",
            Language = "uk",
            BlocksOrder = """["skills","personalInfo","experience","education"]""",
            ContentJson = """
            {
              "personalInfo": {
                "fullName": "Іван Тест",
                "jobTitle": "Senior Developer",
                "email": "ivan@example.com",
                "phone": "+380671234567",
                "location": "Черкаси",
                "summary": "Рядок 1\nРядок 2"
              },
              "experience": [
                {
                  "id": "exp-1796701605568",
                  "position": "Team Lead",
                  "company": "Acme",
                  "startDate": "06.2020",
                  "isCurrent": true,
                  "description": "Керування командою"
                }
              ],
              "education": [
                {
                  "id": "edu-1796701681079",
                  "institution": "ЧНУ",
                  "degree": "Магістр",
                  "fieldOfStudy": "Інженерія ПЗ",
                  "startDate": "2019",
                  "endDate": "2023"
                }
              ],
              "skills": ["C#", "Next.js"]
            }
            """
        };

        await using var photoStream = new MemoryStream(SamplePngBytes);
        var bytes = await generator.GenerateAsync(snapshot, photoStream);
        Assert.NotEmpty(bytes);

        using var ms = new MemoryStream(bytes);
        using var wordDoc = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(ms, isEditable: false);
        var fullText = wordDoc.MainDocumentPart!.Document!.Body!.InnerText;

        Assert.Contains("Іван Тест", fullText, StringComparison.Ordinal);
        Assert.Contains("Senior Developer", fullText, StringComparison.Ordinal);
        Assert.Contains("C#", fullText, StringComparison.Ordinal);
        Assert.Contains("Дотепер", fullText, StringComparison.Ordinal);
        Assert.DoesNotContain("exp-1796701605568", fullText, StringComparison.Ordinal);
        Assert.DoesNotContain("edu-1796701681079", fullText, StringComparison.Ordinal);
        Assert.DoesNotContain("PERSONALINFO", fullText, StringComparison.OrdinalIgnoreCase);

        var idxHeader = fullText.IndexOf("Іван Тест", StringComparison.Ordinal);
        var idxSkills = fullText.IndexOf("НАВИЧКИ", StringComparison.Ordinal);
        var idxSummary = fullText.IndexOf("ПРО СЕБЕ", StringComparison.Ordinal);
        var idxExp = fullText.IndexOf("ДОСВІД РОБОТИ", StringComparison.Ordinal);
        var idxEdu = fullText.IndexOf("ОСВІТА", StringComparison.Ordinal);

        Assert.True(idxHeader >= 0 && idxSkills > idxHeader);
        Assert.True(idxSummary > idxSkills);
        Assert.True(idxExp > idxSummary);
        Assert.True(idxEdu > idxExp);
    }

    [Fact]
    public async Task GuestResumeService_PersistsSkillsAndExportsPdfWithBlocksOrder()
    {
        using var db = TestDb.CreateInMemory();
        var templateId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        db.ResumeTemplates.Add(new ResumeTemplate
        {
            Id = templateId,
            Name = "Classic",
            Slug = "classic-skills-test",
            Description = "d",
            Category = "IT",
            PreviewImageUrl = "/",
            StructureSchemaJson = "{}",
            RendererKey = "classic-v1",
            IsActive = true,
            IsPublished = true
        });
        await db.SaveChangesAsync();

        var service = new GuestResumeService(
            db,
            [new PdfResumeDocumentGenerator()],
            Microsoft.Extensions.Logging.Abstractions.NullLogger<GuestResumeService>.Instance);

        var created = await service.CreateDraftAsync(new CreateGuestResumeRequest { TemplateId = templateId }, null);
        Assert.True(created.IsSuccess);
        var (draft, sessionId) = created.Data;

        var updated = await service.UpdateDraftAsync(
            draft.Id,
            sessionId,
            new UpdateGuestResumeRequest
            {
                Content = new GuestResumeContentDto
                {
                    PersonalInfo = new GuestPersonalInfoDto
                    {
                        FullName = "Іван Гість",
                        JobTitle = "QA",
                        Summary = "Автоматизація"
                    },
                    Experience = [],
                    Education = [],
                    Skills = ["Playwright", "xUnit"]
                }
            });

        Assert.True(updated.IsSuccess);
        Assert.Equal(["Playwright", "xUnit"], updated.Data!.Content.Skills);

        var exported = await service.ExportPdfAsync(
            draft.Id,
            sessionId,
            new ExportGuestPdfRequest
            {
                ColorScheme = "blue",
                FontFamily = "Inter",
                Language = "uk",
                BlocksOrder = ["skills", "personalInfo", "experience", "education"]
            });

        Assert.True(exported.IsSuccess);
        Assert.Equal("%PDF-"u8.ToArray(), exported.Data!.Take(5).ToArray());
    }

    [Fact]
    public async Task AdminAuthService_AcceptsBootstrapPasswordAndAdminHashWhenDefaultPlaceholderIsPresent()
    {
        using var db = TestDb.CreateInMemory();
        var hasher = new BcryptPasswordHasher();
        db.Users.Add(new User
        {
            Id = Guid.NewGuid(),
            Email = "admin@resumemaker.local",
            PasswordHash = hasher.HashPassword("hashed-admin-pass"),
            Role = UserRole.Admin,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var jwt = new Mock<IJwtTokenGenerator>();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AdminBootstrap:Password"] = "bootstrap-admin-pass"
            })
            .Build();

        var service = new AdminAuthService(
            Mock.Of<IUserRepository>(),
            hasher,
            jwt.Object,
            TimeProvider.System,
            db,
            Options.Create(new AdminAccessOptions { AccessPhrase = "rm-admin-2026" }),
            config);

        // Default placeholder must be rejected when real password/bootstrap is active
        var (_, _, defaultErr) = await service.IssueTelegramMagicLinkAsync("rm-admin-2026", 10L, "ivan");
        Assert.NotNull(defaultErr);

        var (bootUrl, _, bootErr) = await service.IssueTelegramMagicLinkAsync("bootstrap-admin-pass", 10L, "ivan");
        Assert.Null(bootErr);
        Assert.Contains("magicToken=", bootUrl, StringComparison.Ordinal);

        var (hashUrl, _, hashErr) = await service.IssueTelegramMagicLinkAsync("hashed-admin-pass", 10L, "ivan");
        Assert.Null(hashErr);
        Assert.Contains("magicToken=", hashUrl, StringComparison.Ordinal);
    }

    [Fact]
    public void TelegramBotWorker_ResolveBotToken_SupportsEnvironmentAndSectionFallbacks()
    {
        var emptyOpts = new TelegramBotOptions { Username = "bot", Token = "" };
        Assert.False(TelegramBotWorker.IsTokenConfigured(emptyOpts, new ConfigurationBuilder().Build()));

        var cfgEnv = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["TELEGRAM_BOT_TOKEN"] = "123:test-env-token" })
            .Build();
        Assert.Equal("123:test-env-token", TelegramBotWorker.ResolveBotToken(emptyOpts, cfgEnv));
        Assert.True(TelegramBotWorker.IsTokenConfigured(emptyOpts, cfgEnv));

        var cfgSection = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Telegram:BotToken"] = "456:test-sec-token" })
            .Build();
        Assert.Equal("456:test-sec-token", TelegramBotWorker.ResolveBotToken(emptyOpts, cfgSection));
    }

    [Fact]
    public async Task TelegramBotWorker_WhenHelpCommand_RepliesWithAvailableCommands()
    {
        var sender = new Mock<ITelegramMessageSender>();
        var worker = new TelegramBotWorker(
            Options.Create(new TelegramBotOptions { Username = "bot", Token = string.Empty }),
            Mock.Of<IServiceScopeFactory>(),
            NullLogger<TelegramBotWorker>.Instance,
            sender.Object);

        await worker.HandleMessageAsync(777L, "/help@resume_maker_assistant_bot", "ivan");

        sender.Verify(s => s.SendMessageAsync(
            777L,
            It.Is<string>(m => m.Contains("/admin", StringComparison.Ordinal) && m.Contains("/start", StringComparison.Ordinal)),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
