namespace Application.Services;

public sealed record PasswordSetupDelivery(
    bool Sent,
    string RecipientEmail,
    string? Message = null, long? JobId = null);

public sealed record PasswordSetupValidation(bool Valid, string? Login = null);

public interface IPasswordSetupService
{
    Task<PasswordSetupDelivery> IssueAsync(
        long loginId,
        string recipientEmail,
        string purpose,
        long? initiatedByLoginId = null,
        CancellationToken cancellationToken = default, long? eventId = null);

    Task<PasswordSetupValidation> ValidateAsync(string token, CancellationToken cancellationToken = default);
    Task<bool> CompleteAsync(string token, string newPassword, CancellationToken cancellationToken = default);
}
