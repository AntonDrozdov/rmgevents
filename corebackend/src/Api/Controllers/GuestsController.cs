using Api.Contracts;
using Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Api.Controllers;

[ApiController]
[Route("api/events/{eventId}/guests")]
[Authorize]
public sealed class GuestsController(IGuestService guestService) : ControllerBase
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

    private static GuestDto MapGuest(Application.Entities.Guest guest) =>
        new(
            guest.Id,
            guest.PublicId,
            guest.EventId,
            guest.GroupId,
            guest.ParentGuestId,
            guest.ParentGuest?.Name,
            guest.Companions.Count(companion => !companion.IsDeleted),
            guest.Group?.Name,
            guest.GuestCategory?.CategoryId,
            guest.GuestCategory?.Category?.Name,
            guest.GuestCategory?.Category?.Color,
            guest.GuestTags
                .Where(item => item.Tag != null)
                .OrderBy(item => item.Tag!.Name)
                .Select(item => new GuestTagDto(
                    item.TagId,
                    item.Tag!.Name,
                    item.Tag.Color))
                .ToList(),
            guest.Name,
            guest.Email,
            guest.Phone,
            guest.Status,
            guest.CreatedByUserId,
            FormatUserName(guest.CreatedByUser),
            guest.CreatedByUser?.Role?.Name,
            guest.CreatedAt,
            guest.ApprovedAt,
            guest.Decisions
                .OrderBy(item => item.CreatedAt)
                .Select(item => new GuestDecisionDto(
                    item.Id,
                    item.ActorUserId,
                    item.Action,
                    item.ActorName,
                    item.CreatedAt, item.FromStatus, item.ToStatus, item.InitiatorKind))
                .ToList(), guest.PlacementId, guest.PlacementSeatNumber,
            guest.IsDeleted,
            guest.DeletedAt,
            guest.DeletedByUserId,
            FormatUserName(guest.DeletedByUser),
            guest.ParentGuest?.Status,
            guest.ManagerApproved || guest.Status is "approved" or "invited", guest.PersonId,
            guest.Person.Surname, guest.Person.FirstName, guest.Person.Patronymic);

    private static Application.Repositories.GuestSelection MapSelection(GuestBulkSelectionRequest request) => new(
        request.SelectAllMatching,
        request.GuestIds ?? [],
        request.ExcludedGuestIds ?? [],
        request.Search,
        request.Statuses ?? [],
        request.IncludeDeleted,
        request.CategoryIds ?? [],
        request.TagIds ?? [],
        request.GroupIds ?? [],
        request.CreatedByUserIds ?? [],
        request.HasCompanions,
        request.IncludeCompanions);

    [HttpGet]
    public async Task<ActionResult<GuestPageDto>> GetGuests(
        long eventId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery(Name = "statuses")] List<string>? statuses = null,
        [FromQuery] bool eligibleForSeating = false,
        [FromQuery(Name = "categoryIds")] List<long>? categoryIds = null,
        [FromQuery(Name = "tagIds")] List<long>? tagIds = null,
        [FromQuery(Name = "groupIds")] List<long>? groupIds = null,
        [FromQuery(Name = "createdByUserIds")] List<long>? createdByUserIds = null,
        [FromQuery] bool hasCompanions = false,
        [FromQuery] bool includeDeleted = false,
        [FromQuery] string? sortBy = null,
        [FromQuery] string? sortDirection = null,
        [FromQuery] bool includeCompanions = false)
    {
        var guests = await guestService.GetGuestsPageByEventAsync(eventId, page, pageSize, search, statuses, eligibleForSeating, categoryIds, tagIds, groupIds, createdByUserIds, hasCompanions, includeDeleted, sortBy, sortDirection, includeCompanions);
        var result = guests.Items.Select(MapGuest).ToList();

        return Ok(new GuestPageDto(
            result,
            guests.TotalCount,
            guests.Page,
            guests.PageSize,
            guests.Companions?.Select(MapGuest).ToList()));
    }

    [Authorize(Policy = "CanCreateGuest")]
    [HttpGet("{guestId:long}")]
    public async Task<ActionResult<GuestDto>> GetGuest(long eventId, long guestId)
    {
        var guest = await guestService.GetGuestAsync(guestId, includeDeleted: true);
        return guest == null || guest.EventId != eventId ? NotFound() : Ok(MapGuest(guest));
    }

    [HttpGet("{guestId:long}/companions")]
    public async Task<ActionResult<List<GuestDto>>> GetCompanions(long eventId, long guestId)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        try
        {
            var parent = await guestService.GetGuestAsync(guestId);
            if (parent == null || parent.EventId != eventId) return NotFound();
            return Ok((await guestService.GetCompanionsAsync(guestId, loginId)).Select(MapGuest).ToList());
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
    }

    [Authorize(Policy = "CanCreateGuest")]
    [HttpPut("{guestId:long}/companions")]
    public async Task<ActionResult<List<GuestDto>>> SaveCompanions(long eventId, long guestId, SaveCompanionsRequest request)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        try
        {
            var parent = await guestService.GetGuestAsync(guestId);
            if (parent == null || parent.EventId != eventId) return NotFound();
            var saved = await guestService.SaveCompanionsAsync(guestId, loginId,
                (request.Companions ?? []).Select(item => (item.Id, item.Name, item.GroupId, item.CategoryId)).ToList(),
                (request.Companions ?? []).Select(item => item.Email).ToList(), (request.Companions ?? []).Select(item => item.GuestId).ToList(),
                (request.Companions ?? []).Select(item => item.NameParts).ToList(), (request.Companions ?? []).Select(item => item.Phone).ToList());
            return Ok(saved.Select(MapGuest).ToList());
        }
        catch (UnauthorizedAccessException ex) { return Forbid(ex.Message); }
        catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
    }

    [Authorize(Policy = "CanCreateGuest")]
    [HttpGet("search")]
    public async Task<ActionResult<List<GuestSearchResultDto>>> SearchGuests(
        long eventId,
        [FromQuery] string? name,
        [FromQuery] string? email,
        [FromQuery] string? phone)
    {
        var guests = await guestService.SearchGuestsForEventAsync(eventId, name, email, phone);

        return Ok(guests.Select(guest => new GuestSearchResultDto(
            guest.Id,
            guest.Name,
            guest.Email,
            guest.Phone,
            guest.Event?.Name,
            guest.Group?.Name,
            guest.Status,
            guest.CreatedAt)).ToList());
    }
    
    [Authorize(Policy = "CanCreateGuest")]
    [HttpPost("with-companions")]
    public async Task<ActionResult<CreateGuestWithCompanionsResponse>> CreateGuestWithCompanions(
        long eventId,
        CreateGuestWithCompanionsRequest request)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        var companions = request.Companions ?? [];

        try
        {
            var created = await guestService.CreateGuestWithCompanionsAsync(
                eventId, loginId, request.Name, request.Email, request.Phone, request.GroupId, request.CategoryId,
                request.TagIds ?? [], companions.Select(item => (item.Name, item.GroupId, item.CategoryId)).ToList(),
                request.PlacementId, request.PlacementSeatNumber, companions.Select(item => item.Email).ToList(), request.GuestId, companions.Select(item => item.GuestId).ToList(),
                request.NameParts, companions.Select(item => item.NameParts).ToList(), companions.Select(item => item.Phone).ToList());
            var response = new CreateGuestWithCompanionsResponse(
                $"Создан гость «{created.Guest.Name}» и сопровождающих: {created.Companions.Count}.",
                MapGuest(created.Guest), created.Companions.Select(MapGuest).ToList());
            return Created($"/guests/{created.Guest.Id}", response);
        }
        catch (UnauthorizedAccessException ex) { return Forbid(ex.Message); }
        catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
    }

    [Authorize(Policy = "CanCreateGuest")]
    [HttpPost]
    public async Task<ActionResult<GuestDto>> CreateGuest(
        long eventId,
        CreateGuestRequest request)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        
        try
        {
            var guest = await guestService.CreateGuestAsync(
                eventId,
                loginId,
                request.Name,
                request.Email,
                request.Phone,
                request.GroupId,
                request.CategoryId,
                request.TagIds ?? [], request.PlacementId, request.PlacementSeatNumber, personId: request.GuestId, nameParts: request.NameParts);
            
            return Created(
                $"/guests/{guest.Id}",
                MapGuest(guest));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Forbid(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }
    
    [Authorize(Policy = "CanApproveGuest")]
    [HttpPost("{guestId}/approve")]
    public async Task<ActionResult<GuestDto>> ApproveGuest(
        long eventId,
        long guestId,
        ApproveGuestRequest request)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        
        try
        {
            if (request.Approve)
            {
                await guestService.ApproveGuestAsync(guestId, loginId);
            }
            else
            {
                await guestService.RejectGuestAsync(guestId, loginId);
            }
            
            var guest = await guestService.GetGuestAsync(guestId);
            if (guest == null)
                return NotFound();
            
            return Ok(MapGuest(guest));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Forbid(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [Authorize(Policy = "CanCreateGuest")]
    [HttpPost("{guestId}/submit-for-review")]
    public async Task<ActionResult<GuestDto>> SubmitGuestForReview(long eventId, long guestId)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        try
        {
            await guestService.SubmitGuestForReviewAsync(guestId, loginId);
            var guest = await guestService.GetGuestAsync(guestId);
            return guest == null ? NotFound() : Ok(MapGuest(guest));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Forbid(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [Authorize(Policy = "CanCreateGuest")]
    [HttpPost("{guestId}/invite")]
    public async Task<ActionResult<GuestDto>> InviteGuest(long eventId, long guestId)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        try
        {
            var existingGuest = await guestService.GetGuestAsync(guestId);
            if (existingGuest == null || existingGuest.EventId != eventId) return NotFound();
            var jobId = await guestService.InviteGuestAsync(guestId, loginId);
            if (jobId.HasValue) return Accepted(new { jobId, status = "pending" });
            var guest = await guestService.GetGuestAsync(guestId);
            return guest == null ? NotFound() : Ok(MapGuest(guest));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("{guestId}/restore-to-saved")]
    public async Task<ActionResult<GuestDto>> RestoreGuestToSaved(long eventId, long guestId)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        try
        {
            await guestService.RestoreGuestToSavedAsync(guestId, loginId);
            var guest = await guestService.GetGuestAsync(guestId);
            return guest == null ? NotFound() : Ok(MapGuest(guest));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [Authorize(Policy = "CanCreateGuest")]
    [HttpPut("{guestId}")]
    public async Task<ActionResult<GuestDto>> UpdateGuest(
        long eventId,
        long guestId,
        UpdateGuestRequest request)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        try
        {
            await guestService.UpdateGuestAsync(
                guestId,
                loginId,
                request.Name,
                request.Email,
                request.Phone,
                request.GroupId,
                request.CategoryId,
                request.TagIds ?? [], request.PlacementId, request.PlacementSeatNumber, request.NameParts);

            var guest = await guestService.GetGuestAsync(guestId);
            return guest == null ? NotFound() : Ok(MapGuest(guest));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Forbid(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [Authorize(Policy = "CanCreateGuest")]
    [HttpDelete("{guestId}")]
    public async Task<IActionResult> DeleteGuest(long eventId, long guestId)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        try
        {
            await guestService.DeleteGuestAsync(guestId, loginId);
            return NoContent();
        }
        catch (UnauthorizedAccessException ex)
        {
            return Forbid(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [Authorize(Policy = "CanCreateGuest")]
    [HttpPost("{guestId}/restore")]
    public async Task<ActionResult<GuestDto>> RestoreDeletedGuest(long eventId, long guestId)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        try
        {
            await guestService.RestoreDeletedGuestAsync(guestId, loginId);
            var guest = await guestService.GetGuestAsync(guestId, includeDeleted: true);
            return guest == null || guest.EventId != eventId ? NotFound() : Ok(MapGuest(guest));
        }
        catch (UnauthorizedAccessException ex) { return Forbid(ex.Message); }
        catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
    }

    [HttpPost("bulk/summary")]
    public async Task<ActionResult<GuestBulkSummaryDto>> GetBulkSummary(long eventId, GuestBulkSelectionRequest request)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        var result = await guestService.GetBulkSummaryAsync(eventId, loginId, MapSelection(request));
        return Ok(new GuestBulkSummaryDto(
            result.SelectedCount,
            result.Actions.Select(action => new GuestBulkActionOptionDto(action.Action, action.Label, action.EligibleCount)).ToList()));
    }

    [HttpPost("bulk/action")]
    public async Task<ActionResult<GuestBulkActionResultDto>> ExecuteBulkAction(long eventId, GuestBulkActionRequest request)
    {
        var loginId = long.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        try
        {
            var result = await guestService.ExecuteBulkActionAsync(eventId, loginId, request.Action, MapSelection(request.Selection));
            return Ok(new GuestBulkActionResultDto(
                result.SelectedCount,
                result.ChangedCount,
                result.SkippedCount,
                result.Reasons.Select(reason => new GuestBulkSkipReasonDto(reason.Reason, reason.Count)).ToList()));
        }
        catch (UnauthorizedAccessException ex) { return Forbid(ex.Message); }
        catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
    }
}
