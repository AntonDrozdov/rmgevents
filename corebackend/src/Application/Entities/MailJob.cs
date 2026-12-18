namespace Application.Entities;

public sealed class MailJob
{
    public long Id { get; set; }
    public string QueueType { get; set; } = "interactive";
    public string MailType { get; set; } = "";
    public string Status { get; set; } = "pending";
    public string IdempotencyKey { get; set; } = "";
    public long? EventId { get; set; }
    public long? EventGuestId { get; set; }
    public long? InitiatedByUserId { get; set; }
    public long? InitiatedByLoginId { get; set; }
    public long? PasswordTokenId { get; set; }
    public string RecipientEmail { get; set; } = "";
    public long[] CompanionIds { get; set; } = [];
    public string? InvitationHash { get; set; }
    public int AttemptCount { get; set; }
    public int MaxAttempts { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset AvailableAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public Guid? LockedBy { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public string? LastError { get; set; }
}

public sealed class PasswordMailAttempt
{
    public long Id { get; set; }
    public long? MailQueueId { get; set; }
    public long LoginId { get; set; }
    public long? InitiatedByLoginId { get; set; }
    public string MailType { get; set; } = "";
    public string RecipientEmail { get; set; } = "";
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string Status { get; set; } = "sending";
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
}
