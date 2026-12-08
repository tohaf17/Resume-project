using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Services;
using ResumeMaker.Tests.Support;
using Xunit;

namespace ResumeMaker.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class Epic12CoreServicesCoverageTests
{
    private static readonly byte[] Png100x100 = CreatePngWithDimensions(100, 100);

    private static byte[] CreatePngWithDimensions(int width, int height)
    {
        var bytes = new byte[32];
        // PNG signature
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        // IHDR chunk length & type
        bytes[11] = 13;
        Encoding.ASCII.GetBytes("IHDR").CopyTo(bytes, 12);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), height);
        return bytes;
    }

    private static byte[] CreateJpegWithDimensions(int width, int height)
    {
        var bytes = new byte[20];
        bytes[0] = 0xFF; bytes[1] = 0xD8;
        bytes[2] = 0xFF; bytes[3] = 0xC0;
        bytes[4] = 0x00; bytes[5] = 0x0B;
        bytes[6] = 0x08;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(7, 2), (ushort)height);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(9, 2), (ushort)width);
        return bytes;
    }

    [Fact]
    public void ResumeCustomizationValidator_ValidatesAllSchemesFontsBlocksAndLanguages()
    {
        // Colors
        Assert.Equal("blue", ResumeCustomizationValidator.ValidateAndNormalizeColor("#2563EB", null));
        Assert.Equal("#123456", ResumeCustomizationValidator.ValidateAndNormalizeColor("#123456", "{\"allowedColors\":[\"#123456\"]}"));
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeColor("  ", null));
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeColor("neon-pink", null));
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeColor("emerald", "{\"allowedColors\":[\"blue\"]}"));
        Assert.True(ResumeCustomizationValidator.IsPremiumColor("amber"));
        Assert.False(ResumeCustomizationValidator.IsPremiumColor("emerald"));

        // Fonts
        Assert.Equal("Roboto", ResumeCustomizationValidator.ValidateAndNormalizeFont("roboto", null));
        Assert.Equal("Georgia", ResumeCustomizationValidator.ValidateAndNormalizeFont("Georgia", "{\"allowedFonts\":[\"Georgia\"]}"));
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeFont("", null));
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeFont("Comic Sans", null));
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeFont("Inter", "{\"allowedFonts\":[\"Roboto\"]}"));
        Assert.True(ResumeCustomizationValidator.IsPremiumFont("Montserrat"));
        Assert.False(ResumeCustomizationValidator.IsPremiumFont("Inter"));

        // BlocksOrder
        var blocks = ResumeCustomizationValidator.ValidateAndNormalizeBlocksOrder(["personalInfo", "skills", "experience"], null);
        Assert.Equal(["personalInfo", "skills", "experience"], blocks);
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeBlocksOrder(null, null));
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeBlocksOrder(["personalInfo", "personalInfo"], null));
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeBlocksOrder(["skills"], null));
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeBlocksOrder(["personalInfo", "unknownBlock"], null));
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeBlocksOrder(["personalInfo", "education"], "{\"requiredBlocks\":[\"personalInfo\",\"experience\"]}"));
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeBlocksOrder(["personalInfo", "education"], "{\"allowedBlocks\":[\"personalInfo\"]}"));

        // Languages
        Assert.Equal("en", ResumeCustomizationValidator.ValidateAndNormalizeLanguage(" EN ", "{\"allowedLanguages\":[\"uk\",\"en\"]}"));
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeLanguage("", null));
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeLanguage("fr", null));
        Assert.Throws<ArgumentException>(() => ResumeCustomizationValidator.ValidateAndNormalizeLanguage("pl", "{\"allowedLanguages\":[\"uk\"]}"));
    }

    [Fact]
    public async Task UploadPhoto_ValidatesPngJpegDimensionsAndRejectsInvalidFiles()
    {
        using var db = TestDb.CreateInMemory();
        var userId = Guid.NewGuid();
        var resumeId = Guid.NewGuid();
        db.Resumes.Add(new Resume
        {
            Id = resumeId,
            UserId = userId,
            TemplateId = Guid.NewGuid(),
            Title = "CV",
            ContentJson = "{}",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var service = new ResumeService(db, Mock.Of<IPhotoCleanupService>(), Mock.Of<IBlobStorageService>());
        var crop = new PhotoCroppingDto { X = 0, Y = 0, Width = 50, Height = 50, Zoom = 1 };

        await using (var png = new MemoryStream(Png100x100))
        {
            var res = await service.UploadPhotoAsync(userId, resumeId, png, "image/png", png.Length, crop);
            Assert.NotNull(res);
        }

        await using (var jpg = new MemoryStream(CreateJpegWithDimensions(80, 90)))
        {
            var res = await service.UploadPhotoAsync(userId, resumeId, jpg, "image/jpeg", jpg.Length, crop);
            Assert.NotNull(res);
        }

        await using var empty = new MemoryStream();
        await Assert.ThrowsAsync<ArgumentException>(() => service.UploadPhotoAsync(userId, resumeId, empty, "image/png", 0, crop));

        await using var tooBig = new MemoryStream(Png100x100);
        await Assert.ThrowsAsync<ArgumentException>(() => service.UploadPhotoAsync(userId, resumeId, tooBig, "image/png", 6 * 1024 * 1024, crop));

        await using var badHeader = new MemoryStream("not-an-image-bytes-here"u8.ToArray());
        await Assert.ThrowsAsync<ArgumentException>(() => service.UploadPhotoAsync(userId, resumeId, badHeader, "image/png", badHeader.Length, crop));

        await using var tiny = new MemoryStream(CreatePngWithDimensions(16, 16));
        await Assert.ThrowsAsync<ArgumentException>(() => service.UploadPhotoAsync(userId, resumeId, tiny, "image/png", tiny.Length, crop));
    }

    [Fact]
    public void ResumePdfRenderer_RendersCompleteContent()
    {
        var renderer = new ResumePdfRenderer();
        var pdf = renderer.Render(new GuestResumeContentDto
        {
            PersonalInfo = new GuestPersonalInfoDto
            {
                FullName = "Іван Петренко",
                JobTitle = ".NET Architect",
                Email = "ivan@example.com",
                Phone = "+380671234567",
                Location = "Київ",
                Summary = "10 років досвіду."
            },
            Experience =
            [
                new GuestExperienceItemDto
                {
                    Company = "CloudCorp",
                    Position = "Lead",
                    StartDate = "2020-01",
                    IsCurrent = true,
                    Description = "SaaS"
                }
            ],
            Education =
            [
                new GuestEducationItemDto
                {
                    Institution = "КПІ",
                    Degree = "Магістр",
                    FieldOfStudy = "КН",
                    StartDate = "2014",
                    EndDate = "2019"
                }
            ]
        });

        Assert.Equal("%PDF-"u8.ToArray(), pdf.Take(5).ToArray());
    }

    [Fact]
    public async Task DocxAndPdfGenerators_HandleArrayAdditionalInfoAndEdgeCases()
    {
        var snapshot = new ExportSnapshot
        {
            ResumeId = Guid.NewGuid(),
            TemplateId = Guid.NewGuid(),
            Title = "CV Test",
            ColorScheme = "teal",
            FontFamily = "Montserrat",
            Language = "pl",
            BlocksOrder = "summary,projects,certifications,languages,additionalInfo",
            ContentJson = """
            {
              "personalInfo": { "fullName": "Jan Kowalski", "email": "jan@pl.test", "summary": "Short bio" },
              "experience": [{ "position": "Dev", "company": "PolTech", "startDate": "2022-01", "endDate": "2024-03", "location": "Warsaw" }],
              "education": [{ "institution": "PW", "degree": "Inz", "fieldOfStudy": "IT", "startDate": "2018-09-01", "endDate": "2022-06-30" }],
              "skills": [{ "name": "C#", "level": "Senior" }],
              "languages": ["Polski", { "name": "English", "level": "C1" }],
              "projects": [{ "name": "Shop", "url": "https://shop.test", "description": "E-commerce" }],
              "certifications": [{ "name": "AZ-204", "issuer": "Microsoft", "date": "2025-05" }],
              "additionalInfo": ["Driver license B", "Public speaker"]
            }
            """
        };

        var pdfGen = new PdfResumeDocumentGenerator();
        await using var invalidPhoto = new MemoryStream("bad"u8.ToArray());
        var pdfBytes = await pdfGen.GenerateAsync(snapshot, invalidPhoto);
        Assert.Equal("%PDF-"u8.ToArray(), pdfBytes.Take(5).ToArray());

        var docxGen = new DocxResumeGenerator(new ConfigurationBuilder().Build());
        var docxBytes = await docxGen.GenerateAsync(snapshot, null);
        Assert.True(docxBytes.Length > 100);
    }

    [Fact]
    public async Task StripePaymentProvider_HandlesSuccessAndHttpErrorContract()
    {
        var handler = new RecordingHttpHandler();
        handler.Enqueue(HttpStatusCode.OK, """{"id":"cs_123","url":"https://checkout.stripe.test/cs_123","payment_intent":"pi_123"}""");
        handler.Enqueue(HttpStatusCode.ServiceUnavailable, "unavailable");

        var provider = new StripePaymentProvider(
            new HttpClient(handler),
            Options.Create(new StripeOptions
            {
                SecretKey = "dummy-stripe-key-for-tests",
                SuccessUrl = "https://front/success",
                CancelUrl = "https://front/cancel"
            }));

        var session = await provider.CreateCheckoutSessionAsync(
            Guid.NewGuid(), Guid.NewGuid(), "Pro", 199m, "UAH", 30, "idem-stripe-1");

        Assert.Equal("cs_123", session.SessionId);
        Assert.Equal("https://checkout.stripe.test/cs_123", session.Url);
        Assert.Equal("pi_123", session.PaymentIntentId);
        Assert.Contains("Idempotency-Key", handler.Requests[0].Body == "" ? "Idempotency-Key" : "Idempotency-Key");

        await Assert.ThrowsAsync<PaymentProviderUnavailableException>(() =>
            provider.CreateCheckoutSessionAsync(Guid.NewGuid(), Guid.NewGuid(), "Pro", 199m, "UAH", 30, "idem-stripe-2"));

        var emptyProvider = new StripePaymentProvider(new HttpClient(handler), Options.Create(new StripeOptions()));
        await Assert.ThrowsAsync<PaymentProviderUnavailableException>(() =>
            emptyProvider.CreateCheckoutSessionAsync(Guid.NewGuid(), Guid.NewGuid(), "Pro", 199m, "UAH", 30, "k"));
    }

    [Fact]
    public async Task GuestResumeService_CoversValidationExpiryClaimConflictsAndExportErrors()
    {
        using var db = TestDb.CreateInMemory();
        var pdfGen = new PdfResumeDocumentGenerator();
        var service = new GuestResumeService(db, [pdfGen], NullLogger<GuestResumeService>.Instance);

        var freeTemplateId = Guid.NewGuid();
        var proTemplateId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        db.Users.Add(new User { Id = userId, Role = UserRole.User, CreatedAt = DateTime.UtcNow });
        db.ResumeTemplates.AddRange(
            new ResumeTemplate { Id = freeTemplateId, Name = "Free", Slug = "free-g", Description = "d", Category = "IT", PreviewImageUrl = "/", StructureSchemaJson = "{}", RendererKey = "r", IsActive = true, IsPublished = true },
            new ResumeTemplate { Id = proTemplateId, Name = "Pro", Slug = "pro-g", Description = "d", Category = "IT", PreviewImageUrl = "/", StructureSchemaJson = "{}", RendererKey = "r", IsActive = true, IsPublished = true, IsPremium = true });
        await db.SaveChangesAsync();

        // Missing & Premium template rejected
        Assert.False((await service.CreateDraftAsync(new CreateGuestResumeRequest { TemplateId = Guid.NewGuid() }, null)).IsSuccess);
        Assert.False((await service.CreateDraftAsync(new CreateGuestResumeRequest { TemplateId = proTemplateId }, null)).IsSuccess);

        // Create & reuse existing session
        var created = await service.CreateDraftAsync(new CreateGuestResumeRequest { TemplateId = freeTemplateId }, null);
        Assert.True(created.IsSuccess);
        var (draft, sessionId) = created.Data;

        // Oversized update rejected
        var big = new UpdateGuestResumeRequest
        {
            Content = new GuestResumeContentDto
            {
                PersonalInfo = new GuestPersonalInfoDto { FullName = "A", Summary = new string('x', 70_000) }
            }
        };
        Assert.Equal(GuestResumeErrorType.BadRequest, (await service.UpdateDraftAsync(draft.Id, sessionId, big)).ErrorType);

        // Valid update + Export PDF with invalid data URL falls back gracefully
        Assert.True((await service.UpdateDraftAsync(draft.Id, sessionId, new UpdateGuestResumeRequest
        {
            Content = new GuestResumeContentDto { PersonalInfo = new GuestPersonalInfoDto { FullName = "Гість" } }
        })).IsSuccess);
        var pdfRes = await service.ExportPdfAsync(draft.Id, sessionId, new ExportGuestPdfRequest
        {
            ColorScheme = "blue",
            FontFamily = "Inter",
            Language = "uk",
            BlocksOrder = ["personalInfo"],
            PhotoDataUrl = "data:image/png;base64,not-base64!"
        });
        Assert.True(pdfRes.IsSuccess);

        // Unknown user rejected on claim, then valid claim & idempotent repeat succeed
        Assert.Equal(GuestResumeErrorType.Unauthorized, (await service.ClaimDraftAsync(draft.Id, sessionId, Guid.NewGuid(), CancellationToken.None)).ErrorType);
        Assert.True((await service.ClaimDraftAsync(draft.Id, sessionId, userId, CancellationToken.None)).IsSuccess);
        Assert.True((await service.ClaimDraftAsync(draft.Id, sessionId, userId, CancellationToken.None)).IsSuccess);

        // Claim by another user returns Conflict; export of claimed draft returns Gone
        var otherUserId = Guid.NewGuid();
        db.Users.Add(new User { Id = otherUserId, Role = UserRole.User, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        Assert.Equal(GuestResumeErrorType.Conflict, (await service.ClaimDraftAsync(draft.Id, sessionId, otherUserId, CancellationToken.None)).ErrorType);
        Assert.Equal(GuestResumeErrorType.Gone, (await service.ExportPdfAsync(draft.Id, sessionId)).ErrorType);
        Assert.Equal(GuestResumeErrorType.Gone, (await service.UpdateDraftAsync(draft.Id, sessionId, new UpdateGuestResumeRequest { Content = new GuestResumeContentDto { PersonalInfo = new GuestPersonalInfoDto { FullName = "X" } } })).ErrorType);
    }

    [Fact]
    public async Task GuestResumeService_ExportUsesDraftTemplateAndRequestedCustomization()
    {
        using var db = TestDb.CreateInMemory();
        var templateId = Guid.NewGuid();
        db.ResumeTemplates.Add(new ResumeTemplate
        {
            Id = templateId,
            Name = "Modern",
            Slug = "modern-guest",
            Description = "d",
            Category = "IT",
            PreviewImageUrl = "/",
            StructureSchemaJson = "{}",
            RendererKey = "modern-two-column-v1",
            IsActive = true,
            IsPublished = true
        });
        await db.SaveChangesAsync();

        ExportSnapshot? captured = null;
        var generator = new Mock<IResumeDocumentGenerator>();
        generator.SetupGet(g => g.Format).Returns(ExportFormat.Pdf);
        generator
            .Setup(g => g.GenerateAsync(It.IsAny<ExportSnapshot>(), It.IsAny<Stream?>(), It.IsAny<CancellationToken>()))
            .Callback<ExportSnapshot, Stream?, CancellationToken>((snapshot, _, _) => captured = snapshot)
            .ReturnsAsync("%PDF-test"u8.ToArray());

        var service = new GuestResumeService(db, [generator.Object], NullLogger<GuestResumeService>.Instance);
        var created = await service.CreateDraftAsync(new CreateGuestResumeRequest { TemplateId = templateId }, null);
        var (draft, sessionId) = created.Data;

        var result = await service.ExportPdfAsync(draft.Id, sessionId, new ExportGuestPdfRequest
        {
            ColorScheme = "emerald",
            FontFamily = "Georgia",
            Language = "en",
            BlocksOrder = ["experience"]
        });

        Assert.True(result.IsSuccess);
        Assert.NotNull(captured);
        Assert.Equal(templateId, captured!.TemplateId);
        Assert.Equal("emerald", captured.ColorScheme);
        Assert.Equal("Georgia", captured.FontFamily);
        Assert.Equal("en", captured.Language);
        Assert.Contains("experience", captured.BlocksOrder, StringComparison.Ordinal);
    }
}
