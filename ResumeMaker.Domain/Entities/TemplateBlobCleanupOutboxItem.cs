namespace ResumeMaker.Domain.Entities;

public sealed class TemplateBlobCleanupOutboxItem
{
    public Guid Id { get; set; }
    public Guid TemplateId { get; set; }
    public string LayoutBlobKey { get; set; } = string.Empty;
    public string PreviewBlobKey { get; set; } = string.Empty;
    public int AttemptCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
}
