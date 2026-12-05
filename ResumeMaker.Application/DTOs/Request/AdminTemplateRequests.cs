namespace ResumeMaker.Application.DTOs.Request;

public sealed record CreateAdminTemplateRequest(
    string? Name,
    string? Slug,
    string? Description,
    string? Category,
    bool IsPremium,
    string? RendererKey);

public sealed record UpdateAdminTemplateRequest(
    string? Name,
    string? Description,
    string? Category,
    bool IsPremium,
    bool IsActive,
    bool IsPublished,
    string? RendererKey,
    string? RowVersion);
