using System.Collections.Generic;

namespace ResumeMaker.Application.DTOs.Request;

public sealed class ExportGuestPdfRequest
{
    public string? ColorScheme { get; set; }
    public string? FontFamily { get; set; }
    public string? Language { get; set; }
    public List<string>? BlocksOrder { get; set; }
    public string? PhotoDataUrl { get; set; }
}