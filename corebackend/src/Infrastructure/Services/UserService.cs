using Application.Repositories;
using Application.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Infrastructure.Services;

public sealed class UserService(
    IUserRepository userRepository,
    ILoginRepository loginRepository,
    IAuthService authService,
    IRoleRepository roleRepository,
    IGroupRepository groupRepository,
    IEventStateGuard eventStateGuard,
    IEventLogService eventLogService,
    IPasswordSetupService passwordSetupService) : IUserService
{
    public async Task<UserCreationResult> CreateUserAsync(
        long eventId,
        long creatorLoginId,
        string loginValue,
        string name,
        string surname,
        string? additionalName,
        string? email,
        string? tel,
        long roleId,
        long groupId,
        long? organizationEmployeeId,
        long? existingLoginId = null)
    {
        if (string.IsNullOrWhiteSpace(loginValue))
            throw new InvalidOperationException("Login is required");

        await eventStateGuard.EnsureActiveAsync(eventId);

        await ValidateRoleAndGroupAsync(eventId, roleId, groupId);
        var creator = await userRepository.GetByLoginAndEventAsync(creatorLoginId, eventId)
            ?? throw new InvalidOperationException("Профиль создателя сотрудника не найден.");

        try
        {
            Application.Entities.Login? login;
            var accountCreated = false;
            if (existingLoginId.HasValue)
            {
                login = await loginRepository.GetByIdAsync(existingLoginId.Value)
                    ?? throw new InvalidOperationException("Выбранная учётная запись сотрудника не найдена.");
                if (!string.Equals(login.LoginValue, loginValue, StringComparison.Ordinal))
                    throw new InvalidOperationException("Логин не соответствует выбранной учётной записи сотрудника.");
            }
            else
            {
                login = await loginRepository.GetByLoginAsync(loginValue);
            }

            if (login != null && await userRepository.GetByLoginAndEventAsync(login.Id, eventId) != null)
                throw new InvalidOperationException(
                    "Сотрудник с таким логином уже существует в этом мероприятии.");

            if (login is null)
            {
                if (!InvitationService.ValidEmail(email))
                    throw new InvalidOperationException("Для новой учётной записи укажите корректный email сотрудника.");
                login = await authService.CreatePendingLoginAsync(loginValue, email!.Trim());
                accountCreated = true;
            }

            var user = new Application.Entities.User
            {
                Id = 0,
                LoginId = login.Id,
                EventId = eventId,
                RoleId = roleId,
                GroupId = groupId,
                OrganizationEmployeeId = organizationEmployeeId,
                CreatedByUserId = creator.Id,
                Name = name,
                Surname = surname,
                AdditionalName = additionalName,
                Email = email,
                Tel = tel,
                CreatedAt = DateTimeOffset.UtcNow
            };

            await userRepository.AddAsync(user);
            await userRepository.SaveChangesAsync();

            var createdUser = await userRepository.GetByIdAsync(user.Id) ?? user;
            await eventLogService.AddAsync(
                eventId,
                creatorLoginId,
                "created",
                "User",
                createdUser.Id,
                "Создан сотрудник",
                $"Сотрудник: {FormatUserName(createdUser)}");

            var passwordSetup = accountCreated
                ? await passwordSetupService.IssueAsync(
                    login.Id,
                    login.AccountEmail!,
                    "initial_setup",
                    creatorLoginId, eventId: eventId)
                : null;

            return new UserCreationResult(createdUser, accountCreated, passwordSetup);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new InvalidOperationException(
                "Сотрудник с таким логином уже существует в этом мероприятии.",
                ex);
        }
    }
    
    public async Task<Application.Entities.User?> GetUserAsync(long userId)
    {
        return await userRepository.GetByIdAsync(userId);
    }
    
    public async Task<Application.Entities.User?> GetUserInEventAsync(long userId, long eventId)
    {
        var user = await userRepository.GetByIdAsync(userId);
        if (user?.EventId != eventId)
            return null;
        return user;
    }

    public async Task<Application.Entities.User?> GetUserByLoginAndEventAsync(long loginId, long eventId)
    {
        return await userRepository.GetByLoginAndEventAsync(loginId, eventId);
    }

    public async Task<List<(Application.Entities.User User, bool AlreadyInEvent)>> SearchUsersForEventAsync(
        long eventId,
        string? login,
        string? surname,
        string? name,
        string? email)
    {
        static string? Normalize(string? value)
        {
            var normalized = value?.Trim();
            return normalized is { Length: >= 2 } ? normalized : null;
        }

        return await userRepository.SearchForEventAsync(
            eventId,
            Normalize(login),
            Normalize(surname),
            Normalize(name),
            Normalize(email),
            10);
    }
    
    public async Task<List<Application.Entities.User>> GetUsersByEventAsync(long eventId)
    {
        return await userRepository.GetByEventIdAsync(eventId);
    }
    
    public async Task UpdateUserAsync(
        long userId,
        long eventId,
        long actorLoginId,
        string loginValue,
        string name,
        string surname,
        string? additionalName,
        string? email,
        string? tel,
        long roleId,
        long groupId)
    {
        if (string.IsNullOrWhiteSpace(loginValue))
            throw new InvalidOperationException("Логин обязателен.");

        var normalizedLogin = loginValue.Trim();
        if (normalizedLogin.Length > 255)
            throw new InvalidOperationException("Логин не должен превышать 255 символов.");

        var user = await userRepository.GetByIdAsync(userId);
        if (user == null)
            throw new InvalidOperationException("Сотрудник не найден.");

        if (user.EventId != eventId)
            throw new InvalidOperationException("Сотрудник не принадлежит этому мероприятию.");

        await eventStateGuard.EnsureActiveAsync(eventId);

        await ValidateRoleAndGroupAsync(eventId, roleId, groupId);

        var targetRole = await roleRepository.GetByIdAsync(roleId)
            ?? throw new InvalidOperationException("Выбранная роль не найдена.");
        var removesAdministratorRole =
            string.Equals(user.Role?.Name, "Administrator", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(targetRole.Name, "Administrator", StringComparison.OrdinalIgnoreCase);

        if (removesAdministratorRole)
        {
            var eventUsers = await userRepository.GetByEventIdAsync(eventId);
            var administratorCount = eventUsers.Count(item =>
                string.Equals(item.Role?.Name, "Administrator", StringComparison.OrdinalIgnoreCase));

            if (administratorCount <= 1)
                throw new InvalidOperationException(
                    "Нельзя изменить роль единственного сотрудника с ролью Administrator.");
        }

        var login = user.Login
            ?? await loginRepository.GetByIdAsync(user.LoginId)
            ?? throw new InvalidOperationException("Учётная запись сотрудника не найдена.");

        if (!string.Equals(login.LoginValue, normalizedLogin, StringComparison.Ordinal))
        {
            var existingLogin = await loginRepository.GetByLoginAsync(normalizedLogin);
            if (existingLogin != null && existingLogin.Id != login.Id)
                throw new InvalidOperationException("Указанный логин уже используется.");

            login.LoginValue = normalizedLogin;
        }

        user.Name = name;
        user.Surname = surname;
        user.AdditionalName = additionalName;
        user.Email = email;
        user.Tel = tel;
        user.RoleId = roleId;
        user.GroupId = groupId;

        try
        {
            await userRepository.UpdateAsync(user);
            await userRepository.SaveChangesAsync();

            await eventLogService.AddAsync(
                eventId,
                actorLoginId,
                "updated",
                "User",
                user.Id,
                "Изменён сотрудник",
                $"Сотрудник: {FormatUserName(user)}");
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new InvalidOperationException("Указанный логин уже используется.", ex);
        }
    }
    
    public async Task AssignRoleAsync(long userId, long eventId, long roleId, long groupId)
    {
        var user = await userRepository.GetByIdAsync(userId);
        if (user == null)
            throw new InvalidOperationException($"User {userId} not found");
        
        if (user.EventId != eventId)
            throw new InvalidOperationException("User is not part of this event");

        await eventStateGuard.EnsureActiveAsync(eventId);

        await ValidateRoleAndGroupAsync(eventId, roleId, groupId);
        
        user.RoleId = roleId;
        user.GroupId = groupId;
        
        await userRepository.UpdateAsync(user);
        await userRepository.SaveChangesAsync();
    }
    
    public async Task DeleteUserAsync(long userId, long actorLoginId)
    {
        var user = await userRepository.GetByIdAsync(userId);
        if (user == null)
            return;

        await eventStateGuard.EnsureActiveAsync(user.EventId);

        if (string.Equals(user.Role?.Name, "Administrator", StringComparison.OrdinalIgnoreCase))
        {
            var eventUsers = await userRepository.GetByEventIdAsync(user.EventId);
            var administratorCount = eventUsers.Count(item =>
                string.Equals(item.Role?.Name, "Administrator", StringComparison.OrdinalIgnoreCase));

            if (administratorCount <= 1)
                throw new InvalidOperationException(
                    "Нельзя удалить единственного сотрудника с ролью Administrator.");
        }

        var eventId = user.EventId;
        var userName = FormatUserName(user);

        await userRepository.DeleteAsync(userId);
        await userRepository.SaveChangesAsync();

        await eventLogService.AddAsync(
            eventId,
            actorLoginId,
            "deleted",
            "User",
            userId,
            "Удалён сотрудник",
            $"Сотрудник: {userName}");
    }

    public async Task<PasswordSetupDelivery> SendPasswordSetupAsync(long userId, long eventId, long actorLoginId)
    {
        var user = await userRepository.GetByIdAsync(userId);
        if (user == null || user.EventId != eventId)
            throw new InvalidOperationException($"User {userId} not found");

        await eventStateGuard.EnsureActiveAsync(eventId);

        var login = user.Login
            ?? await loginRepository.GetByIdAsync(user.LoginId)
            ?? throw new InvalidOperationException($"Login {user.LoginId} not found");
        var accountEmail = login.AccountEmail;
        if (!InvitationService.ValidEmail(accountEmail))
        {
            if (!InvitationService.ValidEmail(user.Email))
                throw new InvalidOperationException("У учётной записи не указан корректный email для отправки ссылки.");
            accountEmail = user.Email!.Trim();
            login.AccountEmail = accountEmail;
            await loginRepository.SaveChangesAsync();
        }

        await authService.InvalidatePasswordAsync(user.LoginId);
        var delivery = await passwordSetupService.IssueAsync(
            user.LoginId,
            accountEmail!,
            "password_reset",
            actorLoginId, eventId: eventId);
        await eventLogService.AddAsync(
            eventId,
            actorLoginId,
            delivery.JobId.HasValue ? "password_setup_queued" : delivery.Sent ? "password_setup_sent" : "password_setup_failed",
            "User",
            user.Id,
            delivery.JobId.HasValue ? "Письмо смены пароля поставлено в очередь" : delivery.Sent ? "Отправлена ссылка смены пароля" : "Не удалось отправить ссылку смены пароля",
            $"Сотрудник: {FormatUserName(user)}");

        return delivery;
    }

    private async Task ValidateRoleAndGroupAsync(long eventId, long roleId, long groupId)
    {
        var role = await roleRepository.GetByIdAsync(roleId);
        if (role == null)
            throw new InvalidOperationException("Выбранная роль не найдена.");

        var group = await groupRepository.GetByIdAsync(groupId);
        if (group == null || group.EventId != eventId)
            throw new InvalidOperationException("Выбранная группа не принадлежит мероприятию.");

        if (!string.Equals(role.Name, "Administrator", StringComparison.OrdinalIgnoreCase))
            return;

        var rootGroups = await groupRepository.GetRootGroupsByEventAsync(eventId);
        if (rootGroups.Count != 1)
            throw new InvalidOperationException("У мероприятия должна быть одна корневая группа.");

        if (group.Id != rootGroups[0].Id)
            throw new InvalidOperationException(
                "Сотрудник с ролью Administrator должен состоять в корневой группе.");
    }

    private static string FormatUserName(Application.Entities.User user)
    {
        var fullName = string.Join(" ", new[] { user.Surname, user.Name, user.AdditionalName }
            .Where(value => !string.IsNullOrWhiteSpace(value)));

        return string.IsNullOrWhiteSpace(fullName) ? user.Login?.LoginValue ?? $"#{user.Id}" : fullName;
    }
}
