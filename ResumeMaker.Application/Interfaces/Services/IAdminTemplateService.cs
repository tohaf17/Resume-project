using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;

namespace ResumeMaker.Application.Interfaces.Services;

public interface IAdminTemplateService
{
    Task<(AdminTemplateResponse? Response, string? Error, bool Conflict)> CreateAsync(
        CreateAdminTemplateRequest request,
        Stream layout,
        string layoutContentType,
        Stream preview,
        string previewContentType,
        CancellationToken cancellationToken = default);

    Task<(AdminTemplateResponse? Response, string? Error, bool Conflict)> UpdateAsync(
        Guid id,
        UpdateAdminTemplateRequest request,
        CancellationToken cancellationToken = default);

    Task<AdminTemplateResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<string?> GetLayoutBlobKeyAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<AdminTemplateListResponse> GetPageAsync(
        int page,
        int pageSize,
        bool? isPublished,
        string? category,
        CancellationToken cancellationToken = default);

    Task<(bool Found, bool InUse, string? Error)> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
