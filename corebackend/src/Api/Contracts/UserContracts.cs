namespace Api.Contracts;

public sealed record UserDto(
    long Id,
    long EventId,
    string Login,
    long RoleId,
    string? RoleName,
    long GroupId,
    string? GroupName,
    long? OrganizationEmployeeId,
    string? Position,
    string? DepartmentName,
    string Name,
    string Surname,
    string? AdditionalName,
    string? Email,
    string? Tel,
    string? CreatedByName,
    string? CreatedByRoleName,
    DateTimeOffset CreatedAt);

public sealed record UserSearchResultDto(
    long Id,
    long LoginId,
    string Login,
    string Name,
    string Surname,
    string? AdditionalName,
    string? Email,
    string? Tel,
    string? EventName,
    string? RoleName,
    string? GroupName,
    bool AlreadyInEvent);

public sealed record CreateUserRequest(
    string Login,
    string Name,
    string Surname,
    string? AdditionalName,
    string? Email,
    string? Tel,
    long RoleId,
    long GroupId,
    long? OrganizationEmployeeId,
    long? ExistingLoginId = null);

public sealed record PasswordSetupDeliveryDto(
    string Status,
    string RecipientEmail,
    string? Message, long? JobId = null);

public sealed record CreateUserResponse(
    UserDto User,
    bool AccountCreated,
    PasswordSetupDeliveryDto? PasswordSetup);

public sealed record UpdateUserRequest(
    string Login,
    string Name,
    string Surname,
    string? AdditionalName,
    string? Email,
    string? Tel,
    long RoleId,
    long GroupId);

public sealed record ResetPasswordResponse(PasswordSetupDeliveryDto PasswordSetup);
