using ResumeMaker.Domain.Enums;

namespace ResumeMaker.Domain.Entities;

public sealed class OAuthState
{
    public Guid Id { get; set; }
    public string StateHash { get; set; } = string.Empty;
    public Guid ActorId { get; set; }
    public string ActorRole { get; set; } = string.Empty;
    public IntegrationProvider Provider { get; set; }
    public string SessionBindingHash { get; set; } = string.Empty;
    public string PkceVerifierEncrypted { get; set; } = string.Empty;
    public string RedirectPath { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ConsumedAt { get; set; }
}
