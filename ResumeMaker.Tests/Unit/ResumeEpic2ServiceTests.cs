using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Services;
using System.Buffers.Binary;
using System.Text.Json;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public sealed class ResumeEpic2ServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly AppDbContext _dbContext;
    private readonly LocalPrivateBlobStorageService _blobStorage;
    private readonly ResumeService _resumeService;

    private readonly Guid _ownerId = Guid.NewGuid();
    private readonly Guid _otherUserId = Guid.NewGuid();
    private readonly Guid _templateId = Guid.NewGuid();

    public ResumeEpic2ServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"resume-service-tests-{Guid.NewGuid():N}");

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"ResumeMakerTestDb_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _dbContext = new AppDbContext(options);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["BlobStorage:RootPath"] = _tempDir,
                ["BlobStorage:SigningKey"] = "Test-Secret-Signing-Key-For-Unit-Tests-2026!"
            })
            .Build();

        _blobStorage = new LocalPrivateBlobStorageService(config);
        var photoCleanup = new PhotoCleanupService(_dbContext);
        _resumeService = new ResumeService(_dbContext, photoCleanup, _blobStorage);

        SeedBaseData();
    }

    private void SeedBaseData()
    {
        _dbContext.ResumeTemplates.Add(new ResumeTemplate
        {
            Id = _templateId,
            Name = "Modern Clean",
            Slug = "modern-clean",
            IsActive = true,
            IsPublished = true,
            CreatedAt = DateTime.UtcNow
        });
        _dbContext.SaveChanges();
    }

    [Fact]
    public async Task UploadPhotoAsync_WhenValidPngAndCropping_SavesPhotoAndReturnsSignedUrl()
    {
        // Arrange (US7E2)
        var created = await _resumeService.CreateAsync(_ownerId, new CreateResumeRequest
        {
            Title = "Backend Developer",
            TemplateId = _templateId
        });

        var pngBytes = CreateMinimalPng(width: 800, height: 600);
        await using var stream = new MemoryStream(pngBytes);
        var cropping = new PhotoCroppingDto { X = 100, Y = 50, Width = 400, Height = 400, Zoom = 1.5 };

        // Act
        var result = await _resumeService.UploadPhotoAsync(
            _ownerId, created.Id, stream, "image/png", pngBytes.Length, cropping);

        // Assert
        Assert.NotNull(result);
        Assert.NotEqual(Guid.Empty, result.PhotoId);
        Assert.Contains("/api/resumes/photo-blob?key=", result.BlobUrl);
        Assert.Equal(cropping, result.Cropping);

        var resumeInDb = await _dbContext.Resumes.SingleAsync(r => r.Id == created.Id);
        Assert.Equal(result.PhotoId, resumeInDb.CurrentPhotoId);
    }

    [Fact]
    public async Task UploadPhotoAsync_WhenValidJpeg_UploadsSuccessfully()
    {
        // Arrange (US7E2)
        var created = await _resumeService.CreateAsync(_ownerId, new CreateResumeRequest
        {
            Title = "QA Engineer",
            TemplateId = _templateId
        });

        var jpegBytes = CreateMinimalJpeg(width: 500, height: 500);
        await using var stream = new MemoryStream(jpegBytes);
        var cropping = new PhotoCroppingDto { X = 0, Y = 0, Width = 500, Height = 500, Zoom = 1.0 };

        // Act
        var result = await _resumeService.UploadPhotoAsync(
            _ownerId, created.Id, stream, "image/jpeg", jpegBytes.Length, cropping);

        // Assert
        Assert.NotNull(result);
        var savedPhoto = await _dbContext.ResumePhotos.SingleAsync(p => p.Id == result.PhotoId);
        Assert.Equal("image/jpeg", savedPhoto.ContentType);
        Assert.Equal(500, savedPhoto.ImageWidth);
    }

    [Fact]
    public async Task UploadPhotoAsync_WhenInvalidFileOrOutOfBoundsCrop_ThrowsAndKeepsPreviousPhoto()
    {
        // Arrange (US7E2 — невдале завантаження не замінює поточне фото)
        var created = await _resumeService.CreateAsync(_ownerId, new CreateResumeRequest
        {
            Title = "Designer",
            TemplateId = _templateId
        });

        var validPng = CreateMinimalPng(400, 400);
        await using var validStream = new MemoryStream(validPng);
        var firstUpload = await _resumeService.UploadPhotoAsync(
            _ownerId,
            created.Id,
            validStream,
            "image/png",
            validPng.Length,
            new PhotoCroppingDto { X = 0, Y = 0, Width = 300, Height = 300, Zoom = 1.0 });

        await using var invalidStream = new MemoryStream("not-an-image"u8.ToArray());

        // Act & Assert 1: невалідний формат файлу
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _resumeService.UploadPhotoAsync(
                _ownerId,
                created.Id,
                invalidStream,
                "image/png",
                12,
                new PhotoCroppingDto { X = 0, Y = 0, Width = 100, Height = 100, Zoom = 1.0 }));

        // Act & Assert 2: координати виходять за межі 400x400
        await using var secondValidStream = new MemoryStream(validPng);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _resumeService.UploadPhotoAsync(
                _ownerId,
                created.Id,
                secondValidStream,
                "image/png",
                validPng.Length,
                new PhotoCroppingDto { X = 250, Y = 0, Width = 200, Height = 200, Zoom = 1.0 }));

        var resumeInDb = await _dbContext.Resumes.SingleAsync(r => r.Id == created.Id);
        Assert.Equal(firstUpload!.PhotoId, resumeInDb.CurrentPhotoId);
    }

    [Fact]
    public async Task GetVersionsAsync_ReturnsExplicitSnapshotsInDescendingOrder_IgnoringAutosave()
    {
        // Arrange (US8E2 — автозбереження не створює версій, явні знімки сортуються за спаданням)
        var created = await _resumeService.CreateAsync(_ownerId, new CreateResumeRequest
        {
            Title = "Fullstack Dev",
            TemplateId = _templateId
        });

        await _resumeService.AutosaveAsync(_ownerId, created.Id, new AutosaveResumeRequest
        {
            Content = ParseJson("""{"summary":"Draft autosave"}""")
        });

        var versionsAfterAutosave = await _resumeService.GetVersionsAsync(_ownerId, created.Id);
        Assert.NotNull(versionsAfterAutosave);
        Assert.Empty(versionsAfterAutosave);

        await _resumeService.UpdateAsync(_ownerId, created.Id, new UpdateResumeRequest
        {
            Title = "Fullstack Dev v1",
            TemplateId = _templateId,
            Content = ParseJson("""{"summary":"Version 1"}"""),
            SaveVersion = true
        });

        await _resumeService.UpdateAsync(_ownerId, created.Id, new UpdateResumeRequest
        {
            Title = "Fullstack Dev v2",
            TemplateId = _templateId,
            Content = ParseJson("""{"summary":"Version 2"}"""),
            SaveVersion = true
        });

        // Act
        var versions = await _resumeService.GetVersionsAsync(_ownerId, created.Id);
        var foreignAccess = await _resumeService.GetVersionsAsync(_otherUserId, created.Id);

        // Assert
        Assert.Null(foreignAccess);
        Assert.NotNull(versions);
        Assert.Equal(2, versions.Count);
        Assert.Equal(2, versions[0].VersionNumber);
        Assert.Equal(1, versions[1].VersionNumber);
    }

    [Fact]
    public async Task RestoreVersionAsync_RestoresDraft_WithoutOverwritingSnapshotOrPublishedVersion()
    {
        // Arrange (US9E2)
        var created = await _resumeService.CreateAsync(_ownerId, new CreateResumeRequest
        {
            Title = "Initial Title",
            TemplateId = _templateId
        });

        await _resumeService.UpdateAsync(_ownerId, created.Id, new UpdateResumeRequest
        {
            Title = "Snapshot v1",
            TemplateId = _templateId,
            Content = ParseJson("""{"role":"Junior"}"""),
            SaveVersion = true
        });

        await _resumeService.UpdateAsync(_ownerId, created.Id, new UpdateResumeRequest
        {
            Title = "Published Senior",
            TemplateId = _templateId,
            Content = ParseJson("""{"role":"Senior"}"""),
            SaveVersion = false
        });

        var published = await _resumeService.PublishAsync(_ownerId, created.Id);
        Assert.NotNull(published);

        // Act: відновлюємо версію 1 у чернетку
        var restored = await _resumeService.RestoreVersionAsync(_ownerId, created.Id, versionNumber: 1);

        // Assert: чернетка відкотилася до v1, але публічна сторінка досі показує "Published Senior"
        Assert.NotNull(restored);
        Assert.Equal("Snapshot v1", restored.Title);
        Assert.Equal("Junior", restored.Content.GetProperty("role").GetString());

        var publicView = await _resumeService.GetPublicBySlugAsync(published.Slug);
        Assert.NotNull(publicView);
        Assert.Equal("Published Senior", publicView.Title);
        Assert.Equal("Senior", publicView.Content.GetProperty("role").GetString());

        var originalSnapshot = await _dbContext.ResumeVersions
            .SingleAsync(v => v.ResumeId == created.Id && v.VersionNumber == 1);
        Assert.Equal("Snapshot v1", originalSnapshot.Title);
    }

    [Fact]
    public async Task PublishAsync_AndGetPublicBySlugAsync_HidesPrivateEditsAndDeletesCleanly()
    {
        // Arrange (US10E2 & US11E2)
        var created = await _resumeService.CreateAsync(_ownerId, new CreateResumeRequest
        {
            Title = "Public Resume",
            TemplateId = _templateId
        });

        await _resumeService.UpdateAsync(_ownerId, created.Id, new UpdateResumeRequest
        {
            Title = "Public Resume v1",
            TemplateId = _templateId,
            Content = ParseJson("""{"skills":["C#","SQL"]}"""),
            SaveVersion = false
        });

        // Act 1: публікація
        var publishResult = await _resumeService.PublishAsync(_ownerId, created.Id);
        Assert.NotNull(publishResult);
        Assert.Equal("Published", publishResult.Status);
        Assert.True(publishResult.Slug.Length >= 16);
        Assert.Equal($"/r/{publishResult.Slug}", publishResult.PublicUrl);

        // Приватне редагування після публікації не повинно потрапити у публічний знімок
        await _resumeService.AutosaveAsync(_ownerId, created.Id, new AutosaveResumeRequest
        {
            Content = ParseJson("""{"skills":["Secret Unfinished Skill"]}""")
        });

        var publicResponse = await _resumeService.GetPublicBySlugAsync(publishResult.Slug);
        Assert.NotNull(publicResponse);
        Assert.Equal("Public Resume v1", publicResponse.Title);
        Assert.Contains("C#", publicResponse.Content.GetRawText());
        Assert.DoesNotContain("Secret Unfinished Skill", publicResponse.Content.GetRawText());

        // Повторна публікація зберігає той самий slug
        var republishResult = await _resumeService.PublishAsync(_ownerId, created.Id);
        Assert.NotNull(republishResult);
        Assert.Equal(publishResult.Slug, republishResult.Slug);

        // Видалення резюме робить публічний slug недоступним (404)
        var deleted = await _resumeService.DeleteAsync(_ownerId, created.Id);
        Assert.True(deleted);
        Assert.Null(await _resumeService.GetPublicBySlugAsync(publishResult.Slug));
    }

    private static JsonElement ParseJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    private static byte[] CreateMinimalPng(int width, int height)
    {
        var bytes = new byte[33];
        // PNG signature
        bytes[0] = 0x89; bytes[1] = 0x50; bytes[2] = 0x4E; bytes[3] = 0x47;
        bytes[4] = 0x0D; bytes[5] = 0x0A; bytes[6] = 0x1A; bytes[7] = 0x0A;
        // IHDR length = 13
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8, 4), 13);
        bytes[12] = (byte)'I'; bytes[13] = (byte)'H'; bytes[14] = (byte)'D'; bytes[15] = (byte)'R';
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), height);
        bytes[24] = 8; // bit depth
        bytes[25] = 2; // RGB
        return bytes;
    }

    private static byte[] CreateMinimalJpeg(int width, int height)
    {
        var bytes = new byte[17];
        bytes[0] = 0xFF; bytes[1] = 0xD8; // SOI
        bytes[2] = 0xFF; bytes[3] = 0xC0; // SOF0
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4, 2), 11); // segment length
        bytes[6] = 8; // precision
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(7, 2), (ushort)height);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(9, 2), (ushort)width);
        bytes[11] = 1; bytes[12] = 1; bytes[13] = 0x11; bytes[14] = 0;
        bytes[15] = 0xFF; bytes[16] = 0xD9; // EOI
        return bytes;
    }

    public void Dispose()
    {
        _dbContext.Dispose();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task UploadPhotoAsync_WhenFileExceeds5Mb_ThrowsArgumentException()
    {
        // Arrange 
        var created = await _resumeService.CreateAsync(_ownerId, new CreateResumeRequest
        {
            Title = "Size Limit Test",
            TemplateId = _templateId
        });

        var oversizedBytes = new byte[(5 * 1024 * 1024) + 1];
        await using var stream = new MemoryStream(oversizedBytes);

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _resumeService.UploadPhotoAsync(
                _ownerId,
                created.Id,
                stream,
                "image/png",
                oversizedBytes.Length,
                new PhotoCroppingDto { X = 0, Y = 0, Width = 100, Height = 100, Zoom = 1.0 }));
    }

    [Fact]
    public async Task UploadPhotoAsync_DeletesUnreferencedOldPhoto_AndKeepsSnapshotReferencedPhoto()
    {
        // Arrange 
        var created = await _resumeService.CreateAsync(_ownerId, new CreateResumeRequest
        {
            Title = "Photo Retention Test",
            TemplateId = _templateId
        });

        var png = CreateMinimalPng(300, 300);
        var crop = new PhotoCroppingDto { X = 0, Y = 0, Width = 200, Height = 200, Zoom = 1.0 };

        await using var s1 = new MemoryStream(png);
        var photo1 = await _resumeService.UploadPhotoAsync(_ownerId, created.Id, s1, "image/png", png.Length, crop);

        await using var s2 = new MemoryStream(png);
        var photo2 = await _resumeService.UploadPhotoAsync(_ownerId, created.Id, s2, "image/png", png.Length, crop);

        Assert.False(await _dbContext.ResumePhotos.AnyAsync(p => p.Id == photo1!.PhotoId));
        Assert.Single(_dbContext.PhotoCleanupOutbox);

        await _resumeService.UpdateAsync(_ownerId, created.Id, new UpdateResumeRequest
        {
            Title = "With Photo 2",
            TemplateId = _templateId,
            Content = ParseJson("{}"),
            SaveVersion = true
        });

        await using var s3 = new MemoryStream(png);
        var photo3 = await _resumeService.UploadPhotoAsync(_ownerId, created.Id, s3, "image/png", png.Length, crop);

        Assert.True(await _dbContext.ResumePhotos.AnyAsync(p => p.Id == photo2!.PhotoId));
        Assert.True(await _dbContext.ResumePhotos.AnyAsync(p => p.Id == photo3!.PhotoId));
        Assert.Single(_dbContext.PhotoCleanupOutbox);
    }

    [Fact]
    public async Task ForeignUserOrMissingVersion_ReturnsNullForPhotoRestoreAndPublish()
    {
        // Arrange
        var created = await _resumeService.CreateAsync(_ownerId, new CreateResumeRequest
        {
            Title = "Private Resume",
            TemplateId = _templateId
        });

        var png = CreateMinimalPng(200, 200);
        await using var stream = new MemoryStream(png);

        // Act & Assert
        var foreignPhoto = await _resumeService.UploadPhotoAsync(
            _otherUserId, created.Id, stream, "image/png", png.Length,
            new PhotoCroppingDto { X = 0, Y = 0, Width = 100, Height = 100, Zoom = 1.0 });
        Assert.Null(foreignPhoto);

        var foreignRestore = await _resumeService.RestoreVersionAsync(_otherUserId, created.Id, 1);
        Assert.Null(foreignRestore);

        var missingVersionRestore = await _resumeService.RestoreVersionAsync(_ownerId, created.Id, 999);
        Assert.Null(missingVersionRestore);

        var foreignPublish = await _resumeService.PublishAsync(_otherUserId, created.Id);
        Assert.Null(foreignPublish);
    }
}