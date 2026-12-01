using System.Text.Json;

namespace ResumeMaker.Application.DTOs.Response;

public sealed record ResumeDetailsResponse
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public Guid TemplateId { get; init; }
    public string Status { get; init; } = string.Empty;
    public JsonElement Content { get; init; }
    public DateTime UpdatedAt { get; init; }
}
