using System.Text.Json;
using System.Text.Json.Serialization;

namespace ResumeMaker.Application.DTOs.Response;

public sealed record ResumeDetailsResponse
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public Guid TemplateId { get; init; }
    public string Status { get; init; } = string.Empty;
    public JsonElement Content { get; init; }
    public DateTime UpdatedAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SavedVersionNumber { get; init; }
}
