using Api.Contracts;
using Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System.Security.Claims;

namespace Api.Controllers;

[ApiController]
[Route("api/events/{eventId}/users")]
[Authorize]
public sealed class UsersController(
    IUserService userService,
    ILogger<UsersController> logger) : ControllerBase
{
    private static string FormatUserName(Application.Entities.User? user)
    {
        if (user == null)
            return string.Empty;

        return string.Join(" ", new[]
        {
            user.Surname,
            user.Name,
            user.AdditionalName
        }.Where(part => !string.IsNullOrWhiteSpace(part)));
    }

    private static UserDto MapUser(Application.Entities.User user) =>
        new(
            user.Id,
            user.EventId,
            user.Login?.LoginValue ?? string.Empty,
            user.RoleId,
            user.Role?.Name,
            user.GroupId,
            user.Group?.Name,
            user.OrganizationEmployeeId,
            user.OrganizationEmployee?.Position,
            user.OrganizationEmployee?.Department?.Name,
            user.Name,
            user.Surname,
            user.AdditionalName,
            user.Email,
            user.Tel,
            FormatUserName(user.CreatedByUser),
            user.CreatedByUser?.Role?.Name,
            user.CreatedAt);

    private static PasswordSetupDeliveryDto MapPasswordSetup(Application.Services.PasswordSetupDelivery delivery) =>
        new(delivery.JobId.HasValue ? "pending" : delivery.Sent ? "sent" : "failed", delivery.RecipientEmail, delivery.Message, delivery.JobId);

    [HttpGet]
    public async Task<ActionResult<List<UserDto>>> GetEventUsers(long eventId)
    {
        var users = await userService.GetUsersByEventAsync(eventId);
        
        var result = users.Select(MapUser).ToList();
        
        return Ok(result);
    }

    [Authorize(Policy = "CanCreateUser")]
    [HttpGet("search")]
    public async Task<ActionResult<List<UserSearchResultDto>>> SearchUsers(
        long eventId,
        [FromQuery] string? login,
        [FromQuery] string? surname,
        [FromQuery] string? name,
        [FromQuery] string? email)
    {
        var users = await userService.SearchUsersForEventAsync(
            eventId, login, surname, name, email);

        return Ok(users.Select(result => new UserSearchResultDto(
            result.User.Id,
            result.User.LoginId,
            result.User.Login?.LoginValue ?? string.Empty,
            result.User.Name,
            result.User.Surname,
            result.User.AdditionalName,
            result.User.Email,
            result.User.Tel,
            result.User.Event?.Name,
            result.User.Role?.Name,
            result.User.Group?.Name,
            result.AlreadyInEvent)).ToList());
    }
    
    [Authorize(Policy = "CanCreateUser")]
    [HttpPost]
    public async Task<ActionResult<CreateUserResponse>> CreateUser(
        long eventId,
        CreateUserRequest request)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        try
        {
            var result = await userService.CreateUserAsync(
                eventId,
                loginId,
                request.Login.Trim(),
                request.Name,
                request.Surname,
                request.AdditionalName,
                request.Email,
                request.Tel,
                request.RoleId,
                request.GroupId,
                request.OrganizationEmployeeId,
                request.ExistingLoginId);
            
            var response = new CreateUserResponse(
                    MapUser(result.User),
                    result.AccountCreated,
                    result.PasswordSetup is null ? null : MapPasswordSetup(result.PasswordSetup));
            return result.PasswordSetup?.JobId != null ? Accepted(response) : Created($"/users/{result.User.Id}", response);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "User creation failed for event {EventId}", eventId);
            return BadRequest(new { message = "Не удалось создать сотрудника. Проверьте введённые данные." });
        }
    }

    [Authorize(Policy = "CanCreateUser")]
    [HttpPut("{userId:long}")]
    public async Task<IActionResult> UpdateUser(
        long eventId,
        long userId,
        UpdateUserRequest request)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        try
        {
            var user = await userService.GetUserInEventAsync(userId, eventId);
            if (user == null)
                return NotFound();

            await userService.UpdateUserAsync(
                userId,
                eventId,
                loginId,
                request.Login,
                request.Name,
                request.Surname,
                request.AdditionalName,
                request.Email,
                request.Tel,
                request.RoleId,
                request.GroupId);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [Authorize(Policy = "CanCreateUser")]
    [HttpPost("{userId:long}/reset-password")]
    [HttpPost("{userId:long}/password-setup-email")]
    public async Task<ActionResult<ResetPasswordResponse>> ResetPassword(long eventId, long userId)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        try
        {
            var delivery = await userService.SendPasswordSetupAsync(userId, eventId, loginId);
            return Accepted(new ResetPasswordResponse(MapPasswordSetup(delivery)));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [Authorize(Policy = "CanCreateUser")]
    [HttpDelete("{userId:long}")]
    public async Task<IActionResult> DeleteUser(long eventId, long userId)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        try
        {
            var user = await userService.GetUserInEventAsync(userId, eventId);
            if (user == null)
                return NotFound();

            await userService.DeleteUserAsync(userId, loginId);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }
}
