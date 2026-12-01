using static System.Net.Mime.MediaTypeNames;

namespace ResumeMaker.Application.DTOs.Response;

public sealed record ResumeListItemResponse
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTime UpdatedAt { get; init; }
}