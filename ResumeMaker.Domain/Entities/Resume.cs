namespace ResumeMaker.Domain.Entities;

public sealed class Resume
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid TemplateId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Status { get; set; } = "Draft";
    public string ContentJson { get; set; } = "{}";
    public string? PublicSlug { get; set; }
    public Guid? PublishedVersionId { get; set; }
    public Guid? CurrentPhotoId { get; set; }
    public string? ColorScheme { get; set; }
    public string? FontFamily { get; set; }
    public string? Language { get; set; }
    public string? BlocksOrder { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
