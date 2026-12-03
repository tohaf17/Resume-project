namespace ResumeMaker.Application.DTOs.Export;

public sealed class EnqueueExportResponse
{
    public Guid JobId { get; set; }
    public string Status { get; set; } = string.Empty;
}