using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Response;

namespace ResumeMaker.Application.Interfaces.Services;

public interface IResumeService
{
    Task<CreateResumeResponse> CreateAsync(
        Guid userId,
        CreateResumeRequest request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ResumeListItemResponse>> GetUserResumesAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<ResumeDetailsResponse?> GetByIdAsync(
        Guid userId,
        Guid resumeId,
        CancellationToken cancellationToken = default);

    Task<ResumeDetailsResponse?> UpdateAsync(
        Guid userId,
        Guid resumeId,
        UpdateResumeRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> AutosaveAsync(
        Guid userId,
        Guid resumeId,
        AutosaveResumeRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(
        Guid userId,
        Guid resumeId,
        CancellationToken cancellationToken = default);

    Task<UploadResumePhotoResponse?> UploadPhotoAsync(
        Guid userId,
        Guid resumeId,
        Stream fileStream,
        string contentType,
        long fileSizeBytes,
        PhotoCroppingDto cropping,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ResumeVersionItemResponse>?> GetVersionsAsync(
        Guid userId,
        Guid resumeId,
        CancellationToken cancellationToken = default);

    Task<ResumeDetailsResponse?> RestoreVersionAsync(
        Guid userId,
        Guid resumeId,
        int versionNumber,
        CancellationToken cancellationToken = default);

    Task<PublishResumeResponse?> PublishAsync(
        Guid userId,
        Guid resumeId,
        CancellationToken cancellationToken = default);

    Task<PublicResumeResponse?> GetPublicBySlugAsync(
        string slug,
        CancellationToken cancellationToken = default);

    Task<ResumeDetailsResponse?> UpdateColorAsync(
        Guid userId,
        Guid resumeId,
        UpdateResumeColorRequest request,
        CancellationToken cancellationToken = default);

    Task<ResumeDetailsResponse?> UpdateFontAsync(
        Guid userId,
        Guid resumeId,
        UpdateResumeFontRequest request,
        CancellationToken cancellationToken = default);

    Task<ResumeDetailsResponse?> UpdateBlocksOrderAsync(
        Guid userId,
        Guid resumeId,
        UpdateResumeBlocksOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<ResumeDetailsResponse?> UpdateLanguageAsync(
        Guid userId,
        Guid resumeId,
        UpdateResumeLanguageRequest request,
        CancellationToken cancellationToken = default);
}