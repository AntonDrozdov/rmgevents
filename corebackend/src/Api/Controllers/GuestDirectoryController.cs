using System.Security.Claims;
using Application.Services;
using Infrastructure.Data;
using Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Api.Controllers;

[ApiController, Authorize, Route("api/events/{eventId:long}")]
public sealed class GuestDirectoryController(ApplicationDbContext db, IPermissionService permissions) : ControllerBase
{
    private long LoginId => long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
    [HttpGet("guest-directory"), Authorize(Policy = "CanCreateGuest")]
    public async Task<IActionResult> Search(long eventId, [FromQuery] string? query,
        [FromQuery] string? surname, [FromQuery] string? firstName, [FromQuery] string? patronymic,
        [FromQuery] string? email, [FromQuery] string? phone)
    {
        if (!(await permissions.GetUserGroupInEventAsync(LoginId, eventId)).HasValue) return StatusCode(403);
        query = query?.Trim();
        surname = surname?.Trim();
        firstName = firstName?.Trim();
        patronymic = patronymic?.Trim();
        email = email?.Trim();
        phone = phone?.Trim();
        var terms = new[] { query, surname, firstName, patronymic, email, phone };
        if (!terms.Any(term => term?.Length >= 2) || terms.Any(term => term?.Length > 255)) return BadRequest(new { message = "Введите от 2 до 255 символов." });
        var people = await new GuestDirectoryService(db, permissions).VisiblePeople(LoginId);
        var matches = people.IgnoreQueryFilters().AsNoTracking();
        if (!string.IsNullOrEmpty(query))
        {
            var pattern = ContainsPattern(query);
            matches = matches.Where(x => EF.Functions.ILike(x.Name, pattern, "\\")
                || (x.Email != null && EF.Functions.ILike(x.Email, pattern, "\\"))
                || (x.Phone != null && EF.Functions.ILike(x.Phone, pattern, "\\")));
        }
        if (!string.IsNullOrEmpty(surname)) matches = matches.Where(x => EF.Functions.ILike(x.Surname, ContainsPattern(surname), "\\"));
        if (!string.IsNullOrEmpty(firstName)) matches = matches.Where(x => EF.Functions.ILike(x.FirstName, ContainsPattern(firstName), "\\"));
        if (!string.IsNullOrEmpty(patronymic)) matches = matches.Where(x => EF.Functions.ILike(x.Patronymic, ContainsPattern(patronymic), "\\"));
        if (!string.IsNullOrEmpty(email)) matches = matches.Where(x => x.Email != null && EF.Functions.ILike(x.Email, ContainsPattern(email), "\\"));
        if (!string.IsNullOrEmpty(phone)) matches = matches.Where(x => x.Phone != null && EF.Functions.ILike(x.Phone, ContainsPattern(phone), "\\"));
        return Ok(await matches
            .OrderBy(x => x.Name).ThenBy(x => x.Id).Take(20)
            .Select(x => new { x.Id, x.Name, x.Surname, x.FirstName, x.Patronymic, x.Email, x.Phone,
                AlreadyAdded = x.Participations.Any(p => p.EventId == eventId),
                DeletedInCurrentEvent = x.Participations.Any(p => p.EventId == eventId && p.IsDeleted) }).ToListAsync());
    }
    private static string ContainsPattern(string value) =>
        "%" + value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    [HttpGet("guests/{guestId:long}/mail-attempts")]
    public async Task<IActionResult> History(long eventId, long guestId)
    {
        var group = await permissions.GetUserGroupInEventAsync(LoginId, eventId);
        var guest = await db.Guests.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.Id == guestId && x.EventId == eventId);
        if (!group.HasValue || guest is null || !await permissions.IsGroupInUserScopeAsync(eventId, guest.GroupId, group.Value)) return StatusCode(403);
        long? visibleOwner = null;
        if (guest.DeliveryOwnerGuestId.HasValue)
        {
            var owner = await db.Guests.SingleOrDefaultAsync(x => x.Id == guest.DeliveryOwnerGuestId && x.EventId == eventId);
            if (owner is not null && await permissions.IsGroupInUserScopeAsync(eventId, owner.GroupId, group.Value)) visibleOwner = owner.Id;
        }
        var stale = DateTimeOffset.UtcNow.AddMinutes(-2);
        return Ok(await db.GuestMailAttempts.AsNoTracking().Where(x => x.GuestId == guestId
            || (visibleOwner.HasValue && x.GuestId == visibleOwner && x.Attachments.Any(a => a.Ticket!.GuestId == guestId))).OrderByDescending(x => x.Id).Take(200)
            .Select(x => new { x.Id, x.MailType, x.RecipientEmail, x.StartedAt, x.CompletedAt,
                Status = x.Status == "sending" && x.StartedAt < stale ? "unknown" : x.Status,
                x.ErrorCode, x.ErrorMessage, x.InitiatedByUserId, x.RetryOfId,
                InitiatedByName = db.Users.Where(user => user.Id == x.InitiatedByUserId)
                    .Select(user => user.Surname + " " + user.Name).FirstOrDefault(),
                Attachments = x.Attachments.Select(a => new { a.TicketId, EventGuestId = a.Ticket!.GuestId }).ToList() }).ToListAsync());
    }
}
