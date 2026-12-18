using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Application.Entities;
using Application.Repositories;
using Application.Services;
using Infrastructure.Data;
using Infrastructure.Repositories;
using Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

public static class GuestStorageChecks
{
    public static async Task Run(ApplicationDbContext db, Action<bool, string> check)
    {
        var columns = await db.Database.SqlQueryRaw<string>("SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_schema = 'corebackend' AND table_name = 'event_guests'").ToListAsync();
        check(columns.Contains("guest_id") && !columns.Contains("name") && !columns.Contains("email") && !columns.Contains("consent_accepted_at"),
            "event participations physically contain no duplicated personal data or consent columns");
        Guest Participation(long eventId, long groupId, GuestPerson? person = null) => new() {
            Name = "Shared person", Email = "shared-person@example.test", Person = person ?? new GuestPerson { Name = "Shared person", Email = "shared-person@example.test" },
            EventId = eventId, GroupId = groupId, CreatedByUserId = 1, CreatedAt = DateTimeOffset.UtcNow, ManagerApproved = true, Status = "approved"
        };
        var first = Participation(1, 2); var second = Participation(2, 5, first.Person);
        db.AddRange(first, second); await db.SaveChangesAsync();
        check(first.PersonId == second.PersonId && first.PublicId != second.PublicId
            && await db.Guests.CountAsync(x => x.PersonId == first.PersonId) == 2,
            "one person has independent event participations and distinct QR identifiers");
        var document = await db.ConsentDocuments.Where(x => x.EventId == null).OrderByDescending(x => x.Id).FirstAsync();
        first.Name = "Updated shared person"; first.ConsentDocumentId = document.Id; first.ConsentAcceptedAt = DateTimeOffset.UtcNow;
        first.Status = "on_review"; await db.SaveChangesAsync();
        var personId = first.PersonId;
        check(await db.Guests.Where(x => x.PersonId == personId).AllAsync(x => x.Name == "Updated shared person")
            && (await db.Guests.AsNoTracking().SingleAsync(x => x.Id == second.Id)).Status == "approved",
            "shared name updates appear in all events without changing independent statuses");
        check(await db.GuestDecisions.AnyAsync(x => x.GuestId == first.Id && x.FromStatus == "approved" && x.ToStatus == "on_review"),
            "status history records an explicit before and after for the correct participation");
        check(await db.Guests.Where(x => x.PersonId == personId).AllAsync(x => x.ConsentDocumentId == document.Id && x.ConsentAcceptedAt != null),
            "consent is stored once on the shared person and reused across participations");
        var duplicate = Participation(1, 2, first.Person); db.Add(duplicate);
        try { await db.SaveChangesAsync(); throw new Exception("Duplicate participation was accepted"); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); check(true, "database uniqueness prevents adding the same person twice to an event"); }
        first = await db.Guests.SingleAsync(x => x.Id == first.Id); second = await db.Guests.SingleAsync(x => x.Id == second.Id);
        var permissions = Stub<IPermissionService>.Create((method, args) => method.Name switch {
            "HasPermissionAsync" => Task.FromResult(true),
            "CanCreateGuestInGroupAsync" => Task.FromResult(true),
            "GetUserGroupInEventAsync" => Task.FromResult<long?>(2),
            "IsGroupInUserScopeAsync" => Task.FromResult(true),
            _ => throw new NotSupportedException(method.Name)
        });
        var directory = new GuestDirectoryService(db, permissions);
        check(await (await directory.VisiblePeople(1)).AnyAsync(x => x.Id == personId), "directory reuses visible people without combining records by email");
        var hidden = Participation(2, 5); hidden.Name = "Hidden directory person"; hidden.Email = "hidden-directory@example.test";
        db.Add(hidden); await db.SaveChangesAsync();
        check(!await (await directory.VisiblePeople(1)).AnyAsync(x => x.Id == hidden.PersonId), "directory never exposes people only present in inaccessible events");
        try { await directory.Resolve(1, 1, hidden.PersonId); throw new Exception("Invisible profile reuse was accepted"); }
        catch (UnauthorizedAccessException) { check(true, "forged shared person IDs cannot bypass source visibility checks"); }
        db.Events.Add(new Event { Id = 9000, Name = "Shared profile event", EventDate = DateOnly.FromDateTime(DateTime.UtcNow), OwnerId = 1, CreatedAt = DateTimeOffset.UtcNow });
        db.Groups.Add(new Group { Id = 9000, EventId = 9000, Name = "Shared profile group", Quota = 100 });
        db.Categories.Add(new Category { Id = 9000, EventId = 9000, Name = "Shared profile category", Color = "#000000" });
        db.Users.Add(new User { Id = 9000, LoginId = 1, EventId = 9000, GroupId = 9000, RoleId = 1, Name = "Storage", Surname = "Test" });
        await db.SaveChangesAsync();
        var lifecycle = new GuestService(new PlacementService(db, permissions, new EventStateGuard(new EventRepository(db))), new GuestRepository(db), new GroupRepository(db), new CategoryRepository(db), new TagRepository(db), permissions,
            new UserRepository(db), new EventStateGuard(new EventRepository(db)), new EventLogService(new EventLogRepository(db), new UserRepository(db)), db: db);
        var reused = await lifecycle.CreateGuestAsync(9000, 1, "Must not overwrite shared name", null, null, 9000, 9000, [], personId: personId);
        check(reused.PersonId == personId && reused.Status == "saved" && reused.Name == "Updated shared person" && reused.Email == "shared-person@example.test",
            "creating participation from the directory reuses identity without overwriting common data or copying statuses");
        var companionSource = Participation(1, 4); companionSource.Name = "Reusable companion"; db.Add(companionSource); await db.SaveChangesAsync();
        var family = await lifecycle.CreateGuestWithCompanionsAsync(9000, 1, "New family owner", null, null, 9000, 9000, [], [("Reusable companion", 9000L, (long?)9000)], companionPersonIds: [companionSource.PersonId]);
        check(family.Companions.Single().PersonId == companionSource.PersonId && family.Companions.Single().ParentGuestId == family.Guest.Id,
            "an existing person can independently participate as a companion in another event");
        var code = new string('C', 64);
        second.InvitationTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
        second.InvitationEmail = second.Email; second.InvitationSentAt = DateTimeOffset.UtcNow; second.Status = "invited";
        var pageTemplate = await db.InvitationTemplates.FirstAsync(x => x.Kind == "page");
        second.InvitationPageSnapshot = JsonSerializer.Serialize(new { Template = pageTemplate, ConsentDocumentId = document.Id });
        var ticketTemplate = await db.TicketTemplates.FirstAsync(x => x.EventId == 1 && x.IsDefault);
        foreach (var eventId in new[] { second.EventId, reused.EventId })
        {
            db.InvitationTemplates.Add(new InvitationTemplate { EventId = eventId, Kind = "page", Name = "Page", IsDefault = true });
            db.TicketTemplates.Add(new TicketTemplate { EventId = eventId, Name = "PDF", IsDefault = true,
                BackgroundImageId = ticketTemplate.BackgroundImageId, QrX = 1200, QrY = 1800, QrSize = 400 });
        }
        second.InvitationTicketSnapshot = JsonSerializer.Serialize(new TicketStyle(ticketTemplate.Id, ticketTemplate.BackgroundImageId, ticketTemplate.QrX, ticketTemplate.QrY, ticketTemplate.QrSize, ticketTemplate.QrRadius));
        await db.SaveChangesAsync();
        var smtp = new InvitationChecks.RecordingMail();
        var placement = new PlacementService(db, permissions, new EventStateGuard(new EventRepository(db)));
        var service = new InvitationService(db, placement, new GuestRepository(db), permissions, new EventStateGuard(new EventRepository(db)), smtp, new TicketRenderer(db),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Smtp:PublicBaseUrl"] = "https://events.test" }).Build(), NullLogger<InvitationService>.Instance);
        check(!(await service.GetPageAsync(code)).ConsentRequired, "registration recognizes existing consent to the current global document");
        var consentAt = second.ConsentAcceptedAt;
        var result = await service.AcceptAsync(code, "Shared registration name", false);
        check(result.Registered && result.TicketSent && second.Status == "invitation_accepted" && first.Status == "on_review" && first.Name == "Shared registration name" && first.ConsentAcceptedAt == consentAt,
            "another event can register using existing global consent while only its own status changes");
        var ticketId = await db.GuestTickets.Where(x => x.GuestId == second.Id && x.IsCurrent).Select(x => x.Id).SingleAsync();
        check(await db.GuestMailAttachments.AnyAsync(x => x.TicketId == ticketId && x.MailAttempt!.GuestId == second.Id && x.MailAttempt.Status == "accepted"),
            "mail history identifies the exact immutable PDF version attached to an accepted SMTP attempt");
        await db.GuestTickets.Where(x => x.Id == ticketId).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsCurrent, false));
        await service.GetTicketAsync(2, second.Id, 1, null);
        check(await db.GuestTickets.CountAsync(x => x.GuestId == second.Id) == 2
            && await db.GuestMailAttachments.AnyAsync(x => x.TicketId == ticketId)
            && await db.GuestTickets.AnyAsync(x => x.Id == ticketId && !x.IsCurrent),
            "new PDF versions preserve the exact historical file referenced by past SMTP attempts");
        var nextDocument = new ConsentDocument { FileName = "new-global-version.pdf", Data = "%PDF-1.4\n%%EOF"u8.ToArray(), CreatedAt = DateTimeOffset.UtcNow };
        db.Add(nextDocument);
        var nextCode = new string('E', 64);
        reused.Status = "invited"; reused.ManagerApproved = true; reused.InvitationEmail = reused.Email; reused.InvitationSentAt = DateTimeOffset.UtcNow;
        reused.InvitationTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(nextCode)));
        reused.InvitationPageSnapshot = second.InvitationPageSnapshot; reused.InvitationTicketSnapshot = second.InvitationTicketSnapshot;
        await db.SaveChangesAsync();
        check((await service.GetPageAsync(nextCode)).ConsentRequired && reused.ConsentDocumentId == document.Id,
            "new global document requires fresh consent without erasing the previously accepted version");
        try { await service.AcceptAsync(nextCode, "New consent name", false); throw new Exception("Missing new consent was accepted"); }
        catch (InvalidOperationException) { check(reused.Status == "invited", "outdated global consent cannot register a new participation without explicit confirmation"); }
        var reconfirmed = await service.AcceptAsync(nextCode, "Reconfirmed shared person", true, consentDocumentId: nextDocument.Id);
        check(reconfirmed.Registered && first.ConsentDocumentId == nextDocument.Id && second.Status == "invitation_accepted" && first.Status == "on_review",
            "reconfirming current consent updates the shared person without changing other event responses");
        first.Status = "invited"; first.InvitationEmail = first.Email; first.InvitationTokenHash = new string('D', 64); await db.SaveChangesAsync();
        first.Email = "updated-shared-person@example.test"; await db.SaveChangesAsync();
        check(first.InvitationTokenHash is null && second.InvitationTokenHash is null && first.Status == "approved" && second.Status == "invitation_accepted"
            && second.InvitationEmail == "shared-person@example.test", "shared email changes invalidate all personal links while preserving accepted responses and historical recipients");
        check(await db.GuestTickets.AnyAsync(x => x.Id == ticketId), "changing shared contacts never deletes previously issued PDF files");
        var attempt = new GuestMailAttempt { GuestId = second.Id, MailType = "tickets", RecipientEmail = second.Email!, Status = "sending", StartedAt = DateTimeOffset.UtcNow.AddMinutes(-3) };
        db.Add(attempt); await db.SaveChangesAsync();
        var historyController = new Api.Controllers.GuestDirectoryController(db, permissions) { ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() } };
        historyController.HttpContext.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, "1")], "test"));
        var history = (Microsoft.AspNetCore.Mvc.OkObjectResult)await historyController.History(2, second.Id);
        var entries = JsonSerializer.SerializeToElement(history.Value);
        check(entries.EnumerateArray().Any(x => x.GetProperty("Id").GetInt64() == attempt.Id && x.GetProperty("Status").GetString() == "unknown"),
            "interrupted sending attempts are displayed as unknown instead of falsely failed or accepted");
    }
}
