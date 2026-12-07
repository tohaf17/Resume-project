using ResumeMaker.Domain.Enums;

namespace ResumeMaker.Domain.Entities;

public enum ExportFormat
{
    Pdf = 1,
    Docx = 2
}

public enum ExportStatus
{
    Queued = 1,
    Processing = 2,
    Completed = 3,
    Failed = 4,
    Expired = 5
}

public sealed class ExportJob
{
    public Guid Id { get; set; }
    public Guid ResumeId { get; set; }
    public Guid UserId { get; set; }

    public ExportFormat Format { get; set; }
    public ExportDestination Destination { get; set; } = ExportDestination.Local;
    public ExportStatus Status { get; set; } = ExportStatus.Queued;

    public string SnapshotJson { get; set; } = "{}";
    public DateTime ResumeUpdatedAt { get; set; }
    public int AttemptCount { get; set; }
    public string? FileKey { get; set; }
    public string? IdempotencyKey { get; set; }
    public string? DriveFileId { get; set; }
    public string? DriveWebViewLink { get; set; }

    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }

    public Resume Resume { get; set; } = null!;
}