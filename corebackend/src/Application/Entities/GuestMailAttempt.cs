namespace Application.Entities;

public sealed class GuestMailAttempt
{
    public long Id { get; set; }
    public long? MailQueueId { get; set; }
    public long GuestId { get; set; }
    public string MailType { get; set; } = "invitation";
    public string RecipientEmail { get; set; } = "";
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
    // Persisted as unknown before SMTP; accepted/error are recorded only when known.
    public string Status { get; set; } = "unknown";
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public long? InitiatedByUserId { get; set; }
    public long? RetryOfId { get; set; }
    public ICollection<GuestMailAttachment> Attachments { get; set; } = [];
}

public sealed class GuestMailAttachment
{
    public long MailAttemptId { get; set; }
    public long TicketId { get; set; }
    public GuestMailAttempt? MailAttempt { get; set; }
    public GuestTicket? Ticket { get; set; }
}
