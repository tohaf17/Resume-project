using System.Text.Json;

namespace ResumeMaker.Application.DTOs.Response;

public sealed record PublicResumeResponse
{
    public string Slug { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public Guid TemplateId { get; init; }
    public JsonElement Content { get; init; }
    public string? ColorScheme { get; init; }
    public string? FontFamily { get; init; }
    public string? Language { get; init; }
    public string? BlocksOrder { get; init; }
    public string? PhotoUrl { get; init; }
    public DateTime PublishedAt { get; init; }
}