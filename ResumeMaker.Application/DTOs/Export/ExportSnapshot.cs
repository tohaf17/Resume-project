namespace ResumeMaker.Application.DTOs.Export;

public sealed class ExportSnapshot
{
    public Guid ResumeId { get; set; }
    public Guid TemplateId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ContentJson { get; set; } = "{}";

    public string? ColorScheme { get; set; }
    public string? FontFamily { get; set; }
    public string? Language { get; set; }
    public string? BlocksOrder { get; set; }

    public Guid? PhotoId { get; set; }
    public string? PhotoBlobKey { get; set; }
    public string? PhotoContentType { get; set; }
    public double? CropX { get; set; }
    public double? CropY { get; set; }
    public double? CropWidth { get; set; }
    public double? CropHeight { get; set; }
    public double? Zoom { get; set; }
}