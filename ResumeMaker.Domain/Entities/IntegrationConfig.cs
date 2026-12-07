using ResumeMaker.Domain.Enums;

namespace ResumeMaker.Domain.Entities;

public sealed class IntegrationConfig
{
    public IntegrationProvider Provider { get; set; }
    public bool IsEnabled { get; set; }
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecretReference { get; set; } = string.Empty;
    public string AllowedScopes { get; set; } = string.Empty;
    public Guid? ConnectedByAdminId { get; set; }
    public DateTime? ConnectedAt { get; set; }
    public DateTime? LastCheckedAt { get; set; }
    public string Status { get; set; } = "Disconnected";
    public string? LastErrorCode { get; set; }
    public DateTime UpdatedAt { get; set; }
}
