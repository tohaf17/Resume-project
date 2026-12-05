using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Resume_Maker.Controllers;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Response;
using ResumeMaker.Application.DTOs.Responses;
using ResumeMaker.Application.Interfaces.Services;
using System.Security.Claims;
using System.Text.Json;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public sealed class ResumesEpic2ControllerTests
{
    [Fact]
    public async Task UploadPhoto_WhenFileIsMissing_ReturnsBadRequest()
    {
        // Arrange
        var controller = CreateResumesController(new StubResumeService(), new StubBlobStorageService(), Guid.NewGuid());

        // Act
        var result = await controller.UploadPhoto(Guid.NewGuid(), file: null, x: 0, y: 0, width: 100, height: 100);

        // Assert
        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task GetVersions_WhenResumeNotFound_ReturnsNotFound()
    {
        // Arrange
        var controller = CreateResumesController(new StubResumeService(), new StubBlobStorageService(), Guid.NewGuid());

        // Act
        var result = await controller.GetVersions(Guid.NewGuid(), CancellationToken.None);

        // Assert
        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task GetPhotoBlob_WhenSignatureInvalid_ReturnsUnauthorized()
    {
        // Arrange
        var controller = CreateResumesController(new StubResumeService(), new StubBlobStorageService(), Guid.NewGuid());

        // Act
        var result = await controller.GetPhotoBlob("resumes/1/photos/a.png", 9999999999, "bad-sig", CancellationToken.None);

        // Assert
        Assert.IsType<UnauthorizedObjectResult>(result);
    }

    [Fact]
    public async Task PublicResumesController_GetBySlug_WhenNotFound_ReturnsNotFound()
    {
        // Arrange
        var controller = new PublicResumesController(new StubResumeService());

        // Act
        var result = await controller.GetBySlug("non-existent-slug-123456", CancellationToken.None);

        // Assert
        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task PublicResumesController_GetBySlug_WhenFound_ReturnsOkWithPublicDto()
    {
        // Arrange
        using var doc = JsonDocument.Parse("""{"name":"Ivan"}""");
        var expected = new PublicResumeResponse
        {
            Slug = "valid-public-slug-123456",
            Title = "Senior .NET Engineer",
            TemplateId = Guid.NewGuid(),
            Content = doc.RootElement.Clone(),
            PublishedAt = DateTime.UtcNow
        };
        var controller = new PublicResumesController(new StubResumeService { PublicResponse = expected });

        // Act
        var result = await controller.GetBySlug(expected.Slug, CancellationToken.None);

        // Assert
        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(expected, ok.Value);
    }

    private static ResumesController CreateResumesController(
    IResumeService resumeService,
    IBlobStorageService blobStorageService,
    Guid userId)
    {
        var controller = new ResumesController(null!, resumeService, blobStorageService);
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "TestAuth");
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
        return controller;
    }

    private sealed class StubBlobStorageService : IBlobStorageService
    {
        public Task DeleteAsync(string blobKey, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task UploadAsync(string blobKey, Stream content, string contentType, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public string GenerateSignedReadUrl(string blobKey, TimeSpan lifetime) => "/signed";

        public bool ValidateSignedUrl(string blobKey, long expiresUnix, string signature) => false;

        public Task<(Stream Content, string ContentType)?> OpenReadAsync(string blobKey, CancellationToken cancellationToken = default)
            => Task.FromResult<(Stream Content, string ContentType)?>(null);
    }

    private sealed class StubResumeService : IResumeService
    {
        public PublicResumeResponse? PublicResponse { get; init; }

        public Task<CreateResumeResponse> CreateAsync(Guid userId, CreateResumeRequest request, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<IReadOnlyList<ResumeListItemResponse>> GetUserResumesAsync(Guid userId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<ResumeDetailsResponse?> GetByIdAsync(Guid userId, Guid resumeId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<ResumeDetailsResponse?> UpdateAsync(Guid userId, Guid resumeId, UpdateResumeRequest request, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<bool> AutosaveAsync(Guid userId, Guid resumeId, AutosaveResumeRequest request, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<bool> DeleteAsync(Guid userId, Guid resumeId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<UploadResumePhotoResponse?> UploadPhotoAsync(Guid userId, Guid resumeId, Stream fileStream, string contentType, long fileSizeBytes, PhotoCroppingDto cropping, CancellationToken cancellationToken = default)
            => Task.FromResult<UploadResumePhotoResponse?>(null);

        public Task<IReadOnlyList<ResumeVersionItemResponse>?> GetVersionsAsync(Guid userId, Guid resumeId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ResumeVersionItemResponse>?>(null);

        public Task<ResumeDetailsResponse?> RestoreVersionAsync(Guid userId, Guid resumeId, int versionNumber, CancellationToken cancellationToken = default)
            => Task.FromResult<ResumeDetailsResponse?>(null);

        public Task<PublishResumeResponse?> PublishAsync(Guid userId, Guid resumeId, CancellationToken cancellationToken = default)
            => Task.FromResult<PublishResumeResponse?>(null);

        public Task<PublicResumeResponse?> GetPublicBySlugAsync(string slug, CancellationToken cancellationToken = default)
            => Task.FromResult(PublicResponse);

        public Task<ResumeDetailsResponse?> UpdateColorAsync(
            Guid userId,
            Guid resumeId,
            UpdateResumeColorRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<ResumeDetailsResponse?>(null);

        public Task<ResumeDetailsResponse?> UpdateFontAsync(
            Guid userId,
            Guid resumeId,
            UpdateResumeFontRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<ResumeDetailsResponse?>(null);

        public Task<ResumeDetailsResponse?> UpdateBlocksOrderAsync(
            Guid userId,
            Guid resumeId,
            UpdateResumeBlocksOrderRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<ResumeDetailsResponse?>(null);

        public Task<ResumeDetailsResponse?> UpdateLanguageAsync(
            Guid userId,
            Guid resumeId,
            UpdateResumeLanguageRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<ResumeDetailsResponse?>(null);
    }

    [Fact]
    public async Task UploadPhoto_WhenCroppingJsonIsInvalid_ReturnsBadRequest()
    {
        // Arrange
        var controller = CreateResumesController(new StubResumeService(), new StubBlobStorageService(), Guid.NewGuid());
        await using var stream = new MemoryStream([0x89, 0x50, 0x4E, 0x47]);
        var formFile = new FormFile(stream, 0, stream.Length, "file", "avatar.png")
        {
            Headers = new HeaderDictionary(),
            ContentType = "image/png"
        };

        // Act
        var result = await controller.UploadPhoto(
            Guid.NewGuid(), formFile, 0, 0, 100, 100, 1.0, cropping: "{invalid-json");

        // Assert
        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task RestoreAndPublish_WhenResumeNotFound_ReturnNotFound()
    {
        // Arrange
        var controller = CreateResumesController(new StubResumeService(), new StubBlobStorageService(), Guid.NewGuid());
        var resumeId = Guid.NewGuid();

        // Act
        var restoreResult = await controller.RestoreVersion(resumeId, 1, CancellationToken.None);
        var publishResult = await controller.Publish(resumeId, CancellationToken.None);

        // Assert
        Assert.IsType<NotFoundObjectResult>(restoreResult);
        Assert.IsType<NotFoundObjectResult>(publishResult);
    }

    [Fact]
    public void PublicResumeResponse_DoesNotExposePrivateOrInternalFields()
    {
        // Arrange & Act
        var propertyNames = typeof(PublicResumeResponse)
            .GetProperties()
            .Select(p => p.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Assert
        Assert.DoesNotContain("UserId", propertyNames);
        Assert.DoesNotContain("Id", propertyNames);
        Assert.DoesNotContain("Status", propertyNames);
        Assert.DoesNotContain("PublishedVersionId", propertyNames);
        Assert.DoesNotContain("CurrentPhotoId", propertyNames);
    }
}
