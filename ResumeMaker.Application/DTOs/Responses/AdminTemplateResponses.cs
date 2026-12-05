namespace ResumeMaker.Application.DTOs.Responses;

public sealed record AdminTemplateResponse(
    Guid Id,
    string Name,
    string Slug,
    string Description,
    string Category,
    bool IsPremium,
    bool IsActive,
    bool IsPublished,
    string RendererKey,
    bool RendererReady,
    string? LayoutUrl,
    string PreviewUrl,
    string StructureSchemaJson,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string RowVersion);

public sealed record AdminTemplateListItemResponse(
    Guid Id,
    string Name,
    string Slug,
    string Category,
    bool IsPremium,
    bool IsActive,
    bool IsPublished,
    string RendererKey,
    bool RendererReady,
    string PreviewUrl,
    DateTime UpdatedAt,
    string RowVersion);

public sealed record AdminTemplateListResponse(
    IReadOnlyList<AdminTemplateListItemResponse> Items,
    int TotalCount,
    int Page,
    int PageSize);
