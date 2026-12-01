using System;
using System.Collections.Generic;
using System.Text;

namespace ResumeMaker.Domain.Entities;

public sealed class ResumeVersion
{
    public Guid Id { get; set; }
    public Guid ResumeId { get; set; }
    public int VersionNumber { get; set; }
    public Guid TemplateId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ContentJson { get; set; } = "{}";
    public DateTime CreatedAt { get; set; }

    public Resume? Resume { get; set; }
}
