using Microsoft.Extensions.Configuration;
using ResumeMaker.Infrastructure.Services;
using System.Text;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public sealed class LocalPrivateBlobStorageServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly LocalPrivateBlobStorageService _storage;

    public LocalPrivateBlobStorageServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"resume-blob-tests-{Guid.NewGuid():N}");
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["BlobStorage:RootPath"] = _tempDir,
                ["BlobStorage:SigningKey"] = "Test-Secret-Signing-Key-For-Unit-Tests-2026!"
            })
            .Build();

        _storage = new LocalPrivateBlobStorageService(config);
    }

    [Fact]
    public async Task UploadAndOpenReadAsync_WhenValidFile_SavesAndReadsBackContent()
    {
        // Arrange
        var blobKey = "resumes/test-id/photos/avatar.png";
        var expectedBytes = Encoding.UTF8.GetBytes("fake-image-binary-payload");
        await using var input = new MemoryStream(expectedBytes);

        // Act
        await _storage.UploadAsync(blobKey, input, "image/png");
        var result = await _storage.OpenReadAsync(blobKey);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("image/png", result.Value.ContentType);
        await using (result.Value.Content)
        {
            using var ms = new MemoryStream();
            await result.Value.Content.CopyToAsync(ms);
            Assert.Equal(expectedBytes, ms.ToArray());
        }
    }

    [Fact]
    public void GenerateSignedReadUrl_AndValidateSignedUrl_WhenValid_ReturnsTrue()
    {
        // Arrange
        var blobKey = "resumes/123/photos/photo.jpg";
        var signedUrl = _storage.GenerateSignedReadUrl(blobKey, TimeSpan.FromMinutes(15));
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(
            new Uri("http://localhost" + signedUrl).Query);

        var key = query["key"].ToString();
        var exp = long.Parse(query["exp"].ToString());
        var sig = query["sig"].ToString();

        // Act
        var isValid = _storage.ValidateSignedUrl(key, exp, sig);

        // Assert
        Assert.True(isValid);
    }

    [Fact]
    public void ValidateSignedUrl_WhenExpired_ReturnsFalse()
    {
        // Arrange
        var blobKey = "resumes/123/photos/photo.jpg";
        var signedUrl = _storage.GenerateSignedReadUrl(blobKey, TimeSpan.FromMinutes(-5));
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(
            new Uri("http://localhost" + signedUrl).Query);

        var exp = long.Parse(query["exp"].ToString());
        var sig = query["sig"].ToString();

        // Act
        var isValid = _storage.ValidateSignedUrl(blobKey, exp, sig);

        // Assert
        Assert.False(isValid);
    }

    [Fact]
    public void ValidateSignedUrl_WhenSignatureTampered_ReturnsFalse()
    {
        // Arrange
        var blobKey = "resumes/123/photos/photo.jpg";
        var signedUrl = _storage.GenerateSignedReadUrl(blobKey, TimeSpan.FromMinutes(15));
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(
            new Uri("http://localhost" + signedUrl).Query);

        var exp = long.Parse(query["exp"].ToString());

        // Act
        var isValid = _storage.ValidateSignedUrl(blobKey, exp, "00000000000000000000000000000000");

        // Assert
        Assert.False(isValid);
    }

    [Fact]
    public async Task UploadAsync_WhenPathTraversalAttempted_ThrowsArgumentException()
    {
        // Arrange
        await using var stream = new MemoryStream([1, 2, 3]);

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _storage.UploadAsync("../../outside-folder/evil.png", stream, "image/png"));
    }

    [Fact]
    public async Task DeleteAsync_WhenBlobExists_RemovesItAndTreatsMissingBlobAsSuccess()
    {
        var blobKey = "exports/test-id/resume.pdf";
        await using var input = new MemoryStream([1, 2, 3]);

        await _storage.UploadAsync(blobKey, input, "application/pdf");
        await _storage.DeleteAsync(blobKey);

        Assert.Null(await _storage.OpenReadAsync(blobKey));
        await _storage.DeleteAsync(blobKey);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
