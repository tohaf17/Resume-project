using System;
using System.Collections.Generic;
using System.Text;

namespace ResumeMaker.Application.DTOs.Request;

public sealed record UpdateResumeColorRequest
{
    public string? ColorScheme { get; init; }
}

public sealed record UpdateResumeFontRequest
{
    public string? FontFamily { get; init; }
}

public sealed record UpdateResumeBlocksOrderRequest
{
    public List<string>? BlocksOrder { get; init; }
}

public sealed record UpdateResumeLanguageRequest
{
    public string? Language { get; init; }
}