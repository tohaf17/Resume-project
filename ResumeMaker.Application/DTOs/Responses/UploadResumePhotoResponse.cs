using ResumeMaker.Application.DTOs.Request;

namespace ResumeMaker.Application.DTOs.Response;

public sealed record UploadResumePhotoResponse
{
    public Guid PhotoId { get; init; }
    public string BlobUrl { get; init; } = string.Empty;
    public PhotoCroppingDto Cropping { get; init; } = new();
}