using System;
using System.Collections.Generic;
using System.Text;

namespace ResumeMaker.Domain.Entities;

public sealed class PhotoCleanupOutboxItem
{
    public Guid Id { get; set; }
    public Guid ResumeId { get; set; }
    public string PhotoKey { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
}
