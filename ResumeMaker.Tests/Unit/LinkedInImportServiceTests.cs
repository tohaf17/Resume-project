using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Moq;
using ResumeMaker.Application.DTOs.Integrations;
using ResumeMaker.Application.Exceptions;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Services;
using ResumeMaker.Tests.Support;
using Xunit;

namespace ResumeMaker.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class LinkedInImportServiceTests : IDisposable
{
    private readonly AppDbContext _db = TestDb.CreateInMemory();
    private readonly Mock<IOAuthIntegrationService> _integrationService = new();
    private readonly Mock<IOAuthProviderClient> _providerClient = new();
    private readonly Mock<IActivityLogService> _activity = new();
    private readonly MutableTimeProvider _time = new();
    private readonly LinkedInImportService _service;
    private readonly Guid _userId = Guid.NewGuid();

    public LinkedInImportServiceTests()
    {
        _activity
            .Setup(a => a.PublishAsync(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        _integrationService
            .Setup(s => s.GetValidUserAccessTokenAsync(_userId, IntegrationProvider.LinkedIn, It.IsAny<CancellationToken>()))
            .ReturnsAsync((new IntegrationToken { Id = Guid.NewGuid(), UserId = _userId, Provider = IntegrationProvider.LinkedIn }, "li-access-token"));

        _service = new LinkedInImportService(_db, _integrationService.Object, _providerClient.Object, _time, _activity.Object);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Import_PreviewMode_MapsFieldsWithWarningsWithoutMutatingResume()
    {
        var resume = new Resume
        {
            Id = Guid.NewGuid(),
            UserId = _userId,
            TemplateId = Guid.NewGuid(),
            Title = "CV",
            ContentJson = """{"personalInfo":{"fullName":"Existing Name","phone":"+380671112233"},"experience":[{"company":"Acme","position":"Dev"}]}"""
        };
        _db.Resumes.Add(resume);
        await _db.SaveChangesAsync();

        _providerClient
            .Setup(p => p.FetchLinkedInProfileAsync("li-access-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LinkedInProfileData(
                "li-sub",
                "Ivan Tukalo",
                "Senior .NET Engineer",
                "ivan@example.com",
                "Kyiv, Ukraine",
                "Backend specialist",
                ["EXPERIENCE_SCOPE_UNAVAILABLE", "EDUCATION_SCOPE_UNAVAILABLE"]));

        var response = await _service.ImportAsync(_userId, new LinkedInImportRequest(resume.Id, "preview"));

        Assert.NotNull(response);
        Assert.Equal("preview", response!.Mode);
        Assert.False(response.Applied);
        Assert.Equal(resume.Id, response.ResumeId);
        Assert.Equal("Ivan Tukalo", response.PersonalInfo.FullName);
        Assert.Equal("Senior .NET Engineer", response.PersonalInfo.JobTitle);
        Assert.Equal("ivan@example.com", response.PersonalInfo.Email);
        Assert.Contains("EXPERIENCE_SCOPE_UNAVAILABLE", response.Warnings);
        Assert.Contains("EDUCATION_SCOPE_UNAVAILABLE", response.Warnings);
        Assert.Contains("fullName", response.AvailableFields);
        Assert.Contains("Existing Name", (await _db.Resumes.AsNoTracking().SingleAsync()).ContentJson);
    }

    [Fact]
    public async Task Import_ApplyMode_MergesPersonalInfoNonDestructivelyIntoOwnedResume()
    {
        var resume = new Resume
        {
            Id = Guid.NewGuid(),
            UserId = _userId,
            TemplateId = Guid.NewGuid(),
            Title = "CV",
            ContentJson = """{"personalInfo":{"fullName":"Old","phone":"+380671112233"},"skills":["C#"]}"""
        };
        _db.Resumes.Add(resume);
        await _db.SaveChangesAsync();

        _providerClient
            .Setup(p => p.FetchLinkedInProfileAsync("li-access-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LinkedInProfileData("sub", "Olena Koval", "Tech Lead", "olena@example.com", "Lviv", null, []));

        var response = await _service.ImportAsync(_userId, new LinkedInImportRequest(resume.Id, "apply"));

        Assert.NotNull(response);
        Assert.True(response!.Applied);
        using var doc = JsonDocument.Parse((await _db.Resumes.AsNoTracking().SingleAsync()).ContentJson);
        Assert.Equal("Olena Koval", doc.RootElement.GetProperty("personalInfo").GetProperty("fullName").GetString());
        Assert.Equal("+380671112233", doc.RootElement.GetProperty("personalInfo").GetProperty("phone").GetString());
        Assert.Equal("C#", doc.RootElement.GetProperty("skills")[0].GetString());
    }

    [Fact]
    public async Task Import_ForeignResume_ReturnsNullAndDoesNotFetchProfile()
    {
        var foreign = new Resume { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), TemplateId = Guid.NewGuid(), Title = "Foreign" };
        _db.Resumes.Add(foreign);
        await _db.SaveChangesAsync();

        var result = await _service.ImportAsync(_userId, new LinkedInImportRequest(foreign.Id, "preview"));

        Assert.Null(result);
        _providerClient.Verify(p => p.FetchLinkedInProfileAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("invalid-mode", null)]
    [InlineData("apply", null)]
    public async Task Import_InvalidModeOrApplyWithoutResumeId_ThrowsArgumentException(string mode, string? resumeId)
    {
        Guid? parsed = resumeId is null ? null : Guid.Parse(resumeId);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.ImportAsync(_userId, new LinkedInImportRequest(parsed, mode)));
    }

    [Fact]
    public async Task Import_ReconnectRequired_PropagatesConflictException()
    {
        _integrationService
            .Setup(s => s.GetValidUserAccessTokenAsync(_userId, IntegrationProvider.LinkedIn, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IntegrationConflictException("INTEGRATION_RECONNECT_REQUIRED", "Reconnect"));

        var ex = await Assert.ThrowsAsync<IntegrationConflictException>(() =>
            _service.ImportAsync(_userId, new LinkedInImportRequest(null, "preview")));
        Assert.Equal("INTEGRATION_RECONNECT_REQUIRED", ex.ErrorCode);
    }
}
