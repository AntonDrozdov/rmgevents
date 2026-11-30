using System.Security.Claims;
using Api.Contracts;
using Application.Repositories;
using Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Controllers;

[ApiController, Authorize, Route("api/events/{eventId:long}/guests")]
public sealed class InvitationsController(IInvitationService invitations) : ControllerBase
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
    public async Task<IActionResult> Send(long eventId, GuestBulkSelectionRequest request)
    {
        try { return Ok(await invitations.SendAsync(eventId, LoginId, Selection(request))); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }
    [HttpGet("{guestId:long}/ticket")]
    public async Task<IActionResult> Ticket(long eventId, long guestId, [FromQuery] long? templateId)
    {
        try { Response.Headers.CacheControl = "private, no-store"; return File(await invitations.GetTicketAsync(eventId, guestId, LoginId, templateId), "application/pdf", $"invitation-{guestId}.pdf"); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }
}

public sealed record AcceptInvitationRequest(string Name, bool Consent, long? ConsentDocumentId = null);

[ApiController, AllowAnonymous, EnableRateLimiting("public-invitations"), Route("api/public/invitations/{code}")]
public sealed class PublicInvitationsController(IInvitationService invitations) : ControllerBase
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
        return Ok(await invitations.AcceptAsync(code, request.Name, request.Consent, consentDocumentId: request.ConsentDocumentId));
    });
    [HttpPost("decline")] public Task<IActionResult> Decline(string code) => Execute(async () => { await invitations.DeclineAsync(code); return NoContent(); });
    [HttpPost("retry-tickets")] public Task<IActionResult> Retry(string code) => Execute(async () => Ok(await invitations.RetryTicketsAsync(code)));
    [HttpGet("tickets/{guestId:long}")] public Task<IActionResult> Ticket(string code, long guestId) => Execute(async () => File(await invitations.GetPublicTicketAsync(code, guestId), "application/pdf", $"invitation-{guestId}.pdf"));
    [HttpGet("consent")] public Task<IActionResult> Consent(string code) => Execute(async () => { var doc = await invitations.GetConsentAsync(code); return File(doc.Data, "application/pdf", "consent.pdf"); });
}
