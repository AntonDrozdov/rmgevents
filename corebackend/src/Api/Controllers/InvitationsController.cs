using System.Security.Claims;
using Api.Contracts;
using Application.Repositories;
using Application.Services;
using Infrastructure.Data;
using Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Controllers;

[ApiController, Authorize, Route("api/events/{eventId:long}/guests")]
public sealed class InvitationsController(IInvitationService invitations, ApplicationDbContext db) : ControllerBase
{
    private long LoginId => long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
    private static GuestSelection Selection(GuestBulkSelectionRequest x) => new(x.SelectAllMatching, x.GuestIds ?? [], x.ExcludedGuestIds ?? [],
        x.Search, x.Statuses ?? [], x.IncludeDeleted, x.CategoryIds ?? [], x.TagIds ?? [], x.GroupIds ?? [], x.CreatedByUserIds ?? [], x.HasCompanions, x.IncludeCompanions);
    [HttpPost("invitations/preview"), Authorize(Policy = "CanCreateGuest")]
    public async Task<IActionResult> Preview(long eventId, GuestBulkSelectionRequest request)
    {
        try { return Ok(await invitations.PreviewAsync(eventId, LoginId, Selection(request))); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }
    [HttpPost("invitations/send"), Authorize(Policy = "CanCreateGuest")]
    public async Task<IActionResult> Send(long eventId, GuestBulkSelectionRequest request, [FromQuery] bool bulk = false)
    {
        try
        {
            var result = await invitations.SendAsync(eventId, LoginId, Selection(request), bulk: bulk);
            return Accepted(new { result.Total, queued = result.SentCount, result.CompanionCount, result.Skipped,
                jobId = !bulk ? result.JobIds.Cast<long?>().FirstOrDefault() : null,
                jobIds = bulk ? null : result.JobIds, status = result.JobIds.Count > 0 ? "pending" : null });
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }
    [HttpGet("{guestId:long}/ticket")]
    public async Task<IActionResult> Ticket(long eventId, long guestId, [FromQuery] long? templateId)
    {
        try {
            Response.Headers.CacheControl = "private, no-store";
            var data = await invitations.GetTicketAsync(eventId, guestId, LoginId, templateId);
            var guest = await db.Guests.Where(x => x.Id == guestId).Select(x => new { EventName = x.Event!.Name, x.Person.Name }).SingleAsync();
            return File(data, "application/pdf", InvitationFileName.Create(guest.EventName, guest.Name));
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }
}

public sealed record AcceptInvitationRequest(string Name, bool Consent, long? ConsentDocumentId = null, Application.Entities.GuestNameParts? NameParts = null, string? Email = null, string? Phone = null);

[ApiController, AllowAnonymous, EnableRateLimiting("public-invitations"), Route("api/public/invitations/{code}")]
public sealed class PublicInvitationsController(IInvitationService invitations, ApplicationDbContext db) : ControllerBase
{
    private async Task<IActionResult> Execute(Func<Task<IActionResult>> action)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        try { return await action(); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }
    [HttpGet] public Task<IActionResult> Get(string code) => Execute(async () => Ok(await invitations.GetPageAsync(code)));
    [HttpPost("accept")] public Task<IActionResult> Accept(string code, AcceptInvitationRequest request) => Execute(async () =>
    {
        var page = await invitations.GetPageAsync(code);
        if (page.ConsentRequired && request.ConsentDocumentId != page.ConsentDocumentId)
            return BadRequest(new { message = "Подтвердите согласие с актуальной версией документа. Обновите страницу." });
        return Delivery(await invitations.AcceptAsync(code, request.Name, request.Consent, consentDocumentId: request.ConsentDocumentId, nameParts: request.NameParts, email: request.Email, phone: request.Phone));
    });
    [HttpPost("decline")] public Task<IActionResult> Decline(string code) => Execute(async () => { await invitations.DeclineAsync(code); return NoContent(); });
    private IActionResult Delivery(InvitationResponse result) => result.JobId.HasValue ? Accepted(result) : Ok(result);
    [HttpPost("retry-tickets")] public Task<IActionResult> Retry(string code) => Execute(async () => Delivery(await invitations.RetryTicketsAsync(code)));
    [HttpGet("tickets/{guestId:long}")] public Task<IActionResult> Ticket(string code, long guestId) => Execute(async () =>
    {
        var data = await invitations.GetPublicTicketAsync(code, guestId);
        var guest = await db.Guests.Where(x => x.Id == guestId).Select(x => new { EventName = x.Event!.Name, x.Person.Name }).SingleAsync();
        return File(data, "application/pdf", InvitationFileName.Create(guest.EventName, guest.Name));
    });
    [HttpGet("mail/{jobId:long}"), EnableRateLimiting("mail-status")]
    public async Task<IActionResult> Status(long jobId, string code)
    {
        Response.Headers.CacheControl = "no-store";
        if (code.Length != 64) return NotFound();
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(code)));
        var job = await db.MailJobs.Where(j => j.Id == jobId && j.MailType == "tickets" && j.InvitationHash == hash
            && db.Guests.Any(g => g.Id == j.EventGuestId && g.InvitationTokenHash == hash &&
                g.Status == "invitation_accepted" && g.ManagerApproved && !g.Event!.IsArchived))
            .Select(j => new { jobId = j.Id, j.Status, message = j.LastError }).SingleOrDefaultAsync();
        return job == null ? NotFound() : Ok(job);
    }
    [HttpGet("consent")] public Task<IActionResult> Consent(string code) => Execute(async () => { var doc = await invitations.GetConsentAsync(code); return File(doc.Data, "application/pdf", "consent.pdf"); });
}

[ApiController, Authorize, Route("api/mail-queue")]
public sealed class MailStatusController(ApplicationDbContext db, IPermissionService permissions) : ControllerBase
{
    [HttpGet("{id:long}/status")]
    public async Task<IActionResult> Get(long id)
    {
        Response.Headers.CacheControl = "no-store";
        var login = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        var job = await db.MailJobs.AsNoTracking().SingleOrDefaultAsync(j => j.Id == id && j.InitiatedByLoginId == login);
        if (job?.EventId is not long eventId) return NotFound();
        var group = await permissions.GetUserGroupInEventAsync(login, eventId);
        if (!group.HasValue) return NotFound();
        if (job.EventGuestId.HasValue)
        {
            var guest = await db.Guests.AsNoTracking().SingleOrDefaultAsync(g => g.Id == job.EventGuestId && g.EventId == eventId);
            if (guest == null || !await permissions.IsGroupInUserScopeAsync(eventId, guest.GroupId, group.Value)) return NotFound();
        }
        else if (!await permissions.HasPermissionAsync(login, eventId, "create_user")) return NotFound();
        return Ok(new { jobId = id, job.Status, message = job.LastError });
    }
}
