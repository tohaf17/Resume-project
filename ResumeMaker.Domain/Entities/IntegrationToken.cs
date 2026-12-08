using ResumeMaker.Domain.Enums;

namespace ResumeMaker.Domain.Entities;

public sealed class IntegrationToken
{
    public Guid Id { get; set; }
    public IntegrationProvider Provider { get; set; }
    public string Scope { get; set; } = string.Empty;
    public string AccessTokenEncrypted { get; set; } = string.Empty;
    public string? RefreshTokenEncrypted { get; set; }
    public DateTime ExpiresAt { get; set; }
    public Guid? ConnectedByAdminId { get; set; }
    public Guid? UserId { get; set; }
    public string SubjectId { get; set; } = string.Empty;
    public DateTime ConnectedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public bool RevocationPending { get; set; }
    public string Status { get; set; } = "Active";
    public Guid ConcurrencyToken { get; set; } = Guid.NewGuid();
}
