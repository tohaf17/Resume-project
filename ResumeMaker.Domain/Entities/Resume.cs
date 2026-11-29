namespace ResumeMaker.Domain.Entities;

public sealed class Resume
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid TemplateId { get; set; }
    public string ContentJson { get; set; } = "{}";
    public DateTime CreatedAt { get; set; }
}
