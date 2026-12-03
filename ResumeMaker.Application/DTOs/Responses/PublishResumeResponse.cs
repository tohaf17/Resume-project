namespace ResumeMaker.Application.DTOs.Response;

public sealed record PublishResumeResponse
{
    public string Slug { get; init; } = string.Empty;
    public string PublicUrl { get; init; } = string.Empty;
    public string Status { get; init; } = "Published";
    public int PublishedVersionNumber { get; init; }
}