namespace ResumeMaker.Application.DTOs.Response;

public sealed record ResumeVersionItemResponse
{
    public int VersionNumber { get; init; }
    public DateTime CreatedAt { get; init; }
}