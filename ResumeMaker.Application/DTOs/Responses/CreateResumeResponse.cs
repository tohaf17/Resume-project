namespace ResumeMaker.Application.DTOs.Response;

public sealed class CreateResumeResponse
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public Guid TemplateId { get; set; }
    public string Status { get; set; } = "Draft";
    public DateTime CreatedAt { get; set; }
}