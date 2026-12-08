namespace ResumeMaker.Application.Options;

public sealed class AdminAccessOptions
{
    public const string SectionName = "AdminAccess";

    public string AccessPhrase { get; set; } = string.Empty;
    public string DefaultAdminEmail { get; set; } = "admin@resumemaker.local";
    public int LinkTtlMinutes { get; set; } = 10;
}
