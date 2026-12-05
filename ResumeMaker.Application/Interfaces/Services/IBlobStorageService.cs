namespace ResumeMaker.Application.Interfaces.Services;

public interface IBlobStorageService
{
    Task UploadAsync(
        string blobKey,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        string blobKey,
        CancellationToken cancellationToken = default);

    string GenerateSignedReadUrl(string blobKey, TimeSpan lifetime);

    bool ValidateSignedUrl(string blobKey, long expiresUnix, string signature);

    Task<(Stream Content, string ContentType)?> OpenReadAsync(
        string blobKey,
        CancellationToken cancellationToken = default);
}
