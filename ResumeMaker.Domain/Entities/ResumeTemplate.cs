//added
using System;
using System.Collections.Generic;
using System.Text;

namespace ResumeMaker.Domain.Entities;

public class ResumeTemplate
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string PreviewImageUrl { get; set; } = string.Empty;
    public string PreviewBlobKey { get; set; } = string.Empty;
    public string LayoutBlobKey { get; set; } = string.Empty;
    public string StructureSchemaJson { get; set; } = "{}";
    public string RendererKey { get; set; } = string.Empty;
    public bool IsPremium { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsPublished { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[]? RowVersion { get; set; }
}
