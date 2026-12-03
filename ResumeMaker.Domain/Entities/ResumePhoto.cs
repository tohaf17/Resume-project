namespace ResumeMaker.Domain.Entities;

public sealed class ResumePhoto
{
    public Guid Id { get; set; }
    public Guid ResumeId { get; set; }
    public string BlobKey { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public int ImageWidth { get; set; }
    public int ImageHeight { get; set; }
    public double CropX { get; set; }
    public double CropY { get; set; }
    public double CropWidth { get; set; }
    public double CropHeight { get; set; }
    public double Zoom { get; set; } = 1.0;
    public bool IsCurrent { get; set; }
    public DateTime CreatedAt { get; set; }
    public Resume? Resume { get; set; }
}