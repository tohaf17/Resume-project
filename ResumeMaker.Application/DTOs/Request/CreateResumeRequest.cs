namespace ResumeMaker.Application.DTOs.Request;

public sealed class CreateResumeRequest
{
    public string Title { get; set; } = string.Empty;
    public Guid TemplateId { get; set; }
}