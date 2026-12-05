using Microsoft.Extensions.Configuration;
using ResumeMaker.Application.Interfaces.Services;
using System.Security.Cryptography;
using System.Text;

namespace ResumeMaker.Infrastructure.Services;

public sealed class LocalPrivateBlobStorageService : IBlobStorageService
{
    private readonly string _storageRoot;
    private readonly byte[] _signingKey;

    public LocalPrivateBlobStorageService(IConfiguration configuration)
    {
        var configuredPath = configuration["BlobStorage:RootPath"];
        _storageRoot = string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(AppContext.BaseDirectory, "App_Data", "private-blobs")
            : configuredPath;

        Directory.CreateDirectory(_storageRoot);

        var secret = configuration["BlobStorage:SigningKey"]
                     ?? configuration["Jwt:Key"]
                     ?? "ResumeMaker-Default-Private-Blob-Signing-Key-2026!";
        _signingKey = Encoding.UTF8.GetBytes(secret);
    }

    public async Task UploadAsync(
        string blobKey,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(blobKey);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (content.CanSeek)
        {
            content.Position = 0;
        }

        await using var fileStream = new FileStream(
            fullPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await content.CopyToAsync(fileStream, cancellationToken);
    }

    public Task DeleteAsync(string blobKey, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(blobKey);
        if (File.Exists(fullPath))
            File.Delete(fullPath);

        return Task.CompletedTask;
    }

    public string GenerateSignedReadUrl(string blobKey, TimeSpan lifetime)
    {
        var expiresUnix = DateTimeOffset.UtcNow.Add(lifetime).ToUnixTimeSeconds();
        var signature = ComputeSignature(blobKey, expiresUnix);
        var encodedKey = Uri.EscapeDataString(blobKey);
        return $"/api/resumes/photo-blob?key={encodedKey}&exp={expiresUnix}&sig={signature}";
    }

    public bool ValidateSignedUrl(string blobKey, long expiresUnix, string signature)
    {
        if (string.IsNullOrWhiteSpace(blobKey) || string.IsNullOrWhiteSpace(signature))
            return false;

        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expiresUnix)
            return false;

        var expectedSignature = ComputeSignature(blobKey, expiresUnix);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expectedSignature),
            Encoding.UTF8.GetBytes(signature));
    }

    public Task<(Stream Content, string ContentType)?> OpenReadAsync(
        string blobKey,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(blobKey);
        if (!File.Exists(fullPath))
        {
            return Task.FromResult<(Stream Content, string ContentType)?>(null);
        }

        var contentType = Path.GetExtension(fullPath).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".pdf" => "application/pdf",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            _ => "image/jpeg"
        };

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Task.FromResult<(Stream Content, string ContentType)?>((stream, contentType));
    }

    private string ResolveSafePath(string blobKey)
    {
        var normalized = blobKey.Replace('\\', '/').TrimStart('/');
        var fullPath = Path.GetFullPath(Path.Combine(_storageRoot, normalized));
        var rootFullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_storageRoot))
                            + Path.DirectorySeparatorChar;

        if (!fullPath.StartsWith(rootFullPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Некоректний ключ об'єкта сховища.");
        }

        return fullPath;
    }

    private string ComputeSignature(string blobKey, long expiresUnix)
    {
        var payload = $"{blobKey}:{expiresUnix}";
        using var hmac = new HMACSHA256(_signingKey);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
