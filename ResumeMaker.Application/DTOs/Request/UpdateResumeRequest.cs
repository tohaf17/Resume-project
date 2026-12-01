using System.Text.Json;

namespace ResumeMaker.Application.DTOs.Request;

public sealed record UpdateResumeRequest
{
    public string Title { get; init; } = string.Empty;
    public Guid TemplateId { get; init; }
    public JsonElement Content { get; init; }
    public bool SaveVersion { get; init; }
    public DateTime? ExpectedUpdatedAt { get; init; }
}