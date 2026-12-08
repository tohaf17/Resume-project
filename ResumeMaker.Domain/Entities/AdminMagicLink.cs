namespace ResumeMaker.Domain.Entities;

public sealed class AdminMagicLink
{
    public Guid Id { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public Guid AdminUserId { get; set; }
    public long TelegramChatId { get; set; }
    public string? TelegramUsername { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? ConsumedAt { get; set; }
}
