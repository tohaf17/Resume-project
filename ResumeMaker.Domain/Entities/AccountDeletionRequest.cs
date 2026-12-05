using ResumeMaker.Domain.Enums;

namespace ResumeMaker.Domain.Entities
{
    public class AccountDeletionRequest
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public AccountDeletionStatus Status { get; set; }
        public DateTime RequestedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public int AttemptCount { get; set; }
        public DateTime? NextAttemptAt { get; set; }
        public string StatusAccessTokenHash { get; set; } = string.Empty;
        public DateTime StatusAccessTokenExpiresAt { get; set; }
        public string? ErrorMessage { get; set; }
    }
}
