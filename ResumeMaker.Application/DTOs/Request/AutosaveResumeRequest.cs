using System.Text.Json;

namespace ResumeMaker.Application.DTOs.Request;

public sealed record AutosaveResumeRequest
{
    public JsonElement Content { get; init; }
}