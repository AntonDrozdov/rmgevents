namespace Application.Entities;

public sealed class PasswordSetupToken
{
    public long Id { get; set; }
    public long LoginId { get; set; }
    public required string TokenHash { get; set; }
    public required string Purpose { get; set; }
    public required string RecipientEmail { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset? InvalidatedAt { get; set; }
    public DateTimeOffset? EmailSentAt { get; set; }
    public string? SendError { get; set; }
    public long? InitiatedByLoginId { get; set; }

    public Login Login { get; set; } = null!;
}
