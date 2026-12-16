namespace Application.Services;

public interface IAuthService
{
    Task<(long LoginId, string Sid, bool MustChangePassword)?> LoginAsync(string login, string password);
    Task<List<(long EventId, string EventName, string RoleName, DateOnly EventDate, DateTimeOffset CreatedAt, string CreatedByName, long? LogoImageId, bool IsArchived)>> GetAvailableEventsAsync(long loginId);
    Task<long?> RegisterUserAsync(string login, string password);
    Task<Entities.Login> CreatePendingLoginAsync(string login, string accountEmail);
    Task InvalidatePasswordAsync(long loginId);
    Task<string?> ChangePasswordAsync(long loginId, string currentPassword, string newPassword);
}
