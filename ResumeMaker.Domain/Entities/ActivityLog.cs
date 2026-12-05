namespace ResumeMaker.Domain.Entities;

public sealed class ActivityLog
{
    public Guid Id { get; set; }
    public Guid EventId { get; set; }
    public Guid? UserId { get; set; }
    public string? ActorRole { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string EventData { get; set; } = "{}";
    public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CorrelationId { get; set; }
}
