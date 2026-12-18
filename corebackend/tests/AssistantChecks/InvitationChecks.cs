using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Application.Entities;
using Application.Repositories;
using Application.Services;
using Infrastructure.Data;
using Infrastructure.Repositories;
using Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using WebApi;

public static class InvitationChecks
{
    public sealed class RecordingMail : IEmailSender
    {
        public sealed record Message(string Email, string Text, string Html, IReadOnlyList<MailFile> Files);
        public List<Message> Messages { get; } = [];
        public bool FailLetters { get; set; }
        public bool FailTickets { get; set; }
        public Func<Task>? BeforeTicketSend { get; set; }
        public void ValidateConfiguration() { }
        public async Task SendAsync(string email, string subject, string text, string html, IReadOnlyList<MailFile> files, CancellationToken ct = default)
        {
            if (files.Any(x => x.ContentType == "application/pdf") && BeforeTicketSend is not null) await BeforeTicketSend();
            if (files.Any(x => x.ContentType == "application/pdf") ? FailTickets : FailLetters)
                throw new InvalidOperationException("Simulated SMTP failure");
            Messages.Add(new(email, text, html, files));
        }
    }
    public static async Task Run(ApplicationDbContext db, Action<bool, string> check)
    {
        await SmtpTransportChecks.Run(check);
        async Task Denied(Func<Task> run, string label)
        {
            try { await run(); }
            catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException) { check(true, label); return; }
            throw new Exception("Expected invitation rejection: " + label);
        }
        var permissions = Stub<IPermissionService>.Create((method, args) => method.Name switch
        {
            "HasPermissionAsync" => Task.FromResult((long)args![1]! == 1),
            "GetUserGroupInEventAsync" => Task.FromResult<long?>((long)args![1]! == 1 ? 2 : null),
            "IsGroupInUserScopeAsync" => Task.FromResult((long)args![0]! == 1 && (long)args[1]! is 2 or 4),
            "CanCreateGuestInGroupAsync" => Task.FromResult((long)args![1]! == 1 && (long)args[2]! is 2 or 4),
            _ => throw new NotSupportedException(method.Name)
        });
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Smtp:PublicBaseUrl"] = "https://events.test" }).Build();
        var smtp = new RecordingMail();
        var placement = new PlacementService(db, permissions, new EventStateGuard(new EventRepository(db)));
        var service = new InvitationService(db, placement, new GuestRepository(db), permissions, new EventStateGuard(new EventRepository(db)), smtp, new TicketRenderer(db), settings, NullLogger<InvitationService>.Instance);
        var imageAssembly = typeof(TicketRenderer).Assembly;
        var resource = imageAssembly.GetManifestResourceNames().First(x => x.StartsWith("Infrastructure.SeedImages.") && x.EndsWith(".jpg"));
        await using var imageStream = imageAssembly.GetManifestResourceStream(resource)!;
        using var imageBuffer = new MemoryStream(); await imageStream.CopyToAsync(imageBuffer);
        var image = new ImageEntity { FileName = "test-background.jpg", ContentType = "image/jpeg", Data = imageBuffer.ToArray(), CreatedAt = DateTimeOffset.UtcNow };
        db.Add(image); await db.SaveChangesAsync();
        await db.TicketTemplates.Where(x => x.EventId == 1).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsDefault, false));
        db.TicketTemplates.Add(new TicketTemplate { EventId = 1, Name = "Invitation check", BackgroundImageId = image.Id, QrX = 1600, QrY = 2400, QrSize = 400, QrRadius = 24, IsDefault = true });
        db.InvitationTemplates.AddRange(new InvitationTemplate { EventId = 1, Kind = "email", Name = "Email", Text = "<b>RMG {eventName}</b>", IsDefault = true },
            new InvitationTemplate { EventId = 1, Kind = "page", Name = "Page", Text = "RMG {eventName}", IsDefault = true });
        var consent = new ConsentDocument { EventId = null, FileName = "consent.pdf", Data = "%PDF-1.4\n%%EOF"u8.ToArray(), CreatedAt = DateTimeOffset.UtcNow };
        db.Add(consent); await db.SaveChangesAsync();
        Guest NewGuest(string name, string? email = null, Guest? parent = null) => new() {
            EventId = 1, GroupId = 2, Name = name, Email = email, Status = "approved", ManagerApproved = true,
            ParentGuest = parent, CreatedByUserId = 1, CreatedAt = DateTimeOffset.UtcNow,
            GuestCategory = new GuestCategory { CategoryId = 1 }
        };
        var main = NewGuest("Original guest", "main@example.test");
        var ownEmail = NewGuest("Own email companion", "companion@example.test", main);
        var noEmail = NewGuest("No email companion", null, main);
        var excluded = NewGuest("Excluded companion", null, main);
        db.AddRange(main, ownEmail, noEmail, excluded); await db.SaveChangesAsync();
        GuestSelection Selection(params long[] ids) => new(false, ids, [], null, [], false, [], [], [], [], false);
        var selection = Selection(main.Id) with { IncludeCompanions = true, ExcludedGuestIds = [excluded.Id] };
        var preview = await service.PreviewAsync(1, 1, selection);
        check(preview.EmailCount == 2 && preview.CompanionCount == 1 && preview.Guests.Count == 3, "invitation preview respects selected family members and individual email delivery");
        var sent = await service.SendAsync(1, 1, selection);
        check(sent.SentCount == 2 && sent.CompanionCount == 1 && sent.Errors.Count == 0 && smtp.Messages.Count == 2, "invitation letters go only to selected guests with email");
        check(await db.GuestMailAttempts.CountAsync(x => x.MailType == "invitation" && x.Status == "accepted") == 2,
            "successful initial letters have independent durable SMTP journal entries");
        check(excluded.Status == "approved" && excluded.DeliveryOwnerGuestId is null && noEmail.Status == "invited" && noEmail.DeliveryOwnerGuestId == main.Id,
            "selected companions without email are linked to the main guest while excluded companions remain unchanged");
        check(smtp.Messages[0].Html.Contains("&lt;b&gt;") && !smtp.Messages[0].Html.Contains("<b>"), "invitation letter text is HTML-escaped");
        string Code(string email) => Regex.Match(smtp.Messages.Last(x => x.Email == email && x.Text.Contains("/approve/")).Text, "/approve/([0-9A-F]{64})").Groups[1].Value;
        var code = Code("main@example.test"); var ownCode = Code("companion@example.test");
        check(code.Length == 64 && code != ownCode && main.InvitationTokenHash != code && main.InvitationTokenHash?.Length == 64,
            "each email guest receives a distinct random code and only its hash is stored");
        var repeatInvitation = await service.SendAsync(1, 1, Selection(main.Id));
        check(repeatInvitation.SentCount == 1 && repeatInvitation.Errors.Count == 0
            && noEmail.DeliveryOwnerGuestId == main.Id && noEmail.Status == "invited",
            "resending an invited guest letter preserves their existing email-less companion delivery links");
        await Denied(() => service.GetPageAsync(code), "resending an invited letter invalidates the previous personal link");
        code = Code("main@example.test");
        var page = await service.GetPageAsync(code);
        check(page.Email == "main@example.test" && page.Phone == main.Phone, "invitation page exposes the guest contacts for editing");
        check(page.Status == "invited" && main.Status == "invited", "reading invitation page never changes the guest response");
        await Denied(() => service.GetPageAsync("broken"), "malformed invitation code is rejected");
        await Denied(() => service.GetPageAsync(new string('0', 64)), "unknown invitation code is rejected");
        await Denied(() => service.AcceptAsync(code, "New name", false), "backend requires explicit personal data consent");
        await Denied(() => service.AcceptAsync(code, " ", true), "empty invitation name is rejected");
        await Denied(() => service.AcceptAsync(code, new string('a', 256), true), "overlong invitation name is rejected");
        await Denied(() => service.AcceptAsync(code, "Name\nInjected", true), "control characters in invitation name are rejected");
        check(main.Status == "invited" && main.Name == "Original guest", "invalid registration never overwrites guest data");
        await Denied(() => service.AcceptAsync(code, "New name", true, email: "bad-address"), "registration rejects an invalid email before changing contacts");
        await Denied(() => service.AcceptAsync(code, "New name", true, phone: new string('1', 21)), "registration rejects phone numbers longer than the storage limit");
        var updatedConsent = new ConsentDocument { EventId = null, FileName = "new-consent.pdf", Data = "%PDF-1.4\n%%EOF"u8.ToArray(), CreatedAt = DateTimeOffset.UtcNow };
        db.ConsentDocuments.Add(updatedConsent);
        await db.SaveChangesAsync();
        check((await service.GetPageAsync(code)).ConsentDocumentId == updatedConsent.Id, "invitation forms use the current global consent document");
        await Denied(() => service.AcceptAsync(code, "New name", true, consentDocumentId: consent.Id), "an outdated consent document cannot be confirmed after its version changes");
        var activePage = await db.InvitationTemplates.SingleAsync(x => x.EventId == 1 && x.Kind == "page" && x.IsDefault);
        var activeStyle = await db.TicketTemplates.SingleAsync(x => x.EventId == 1 && x.IsDefault);
        activePage.Text = "Updated {eventName}";
        activeStyle.QrSize = 360;
        await db.SaveChangesAsync();
        check((await service.GetPageAsync(code)).Template.Text == activePage.Text,
            "an existing link shows the current page template");
        smtp.FailTickets = true;
        smtp.BeforeTicketSend = async () =>
        {
            await using var observer = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(db.Database.GetConnectionString()).Options);
            check(await observer.GuestTickets.CountAsync(x => x.GuestId == main.Id || x.GuestId == noEmail.Id) == 2
                && await observer.Guests.AnyAsync(x => x.Id == main.Id && x.Status == "invitation_accepted"),
                "registration and all family PDFs are committed and visible to another connection before SMTP starts");
        };
        var accepted = await service.AcceptAsync(code, "  Новое ФИО гостя  ", true, email: " updated@example.test ", phone: " +79991234567 ");
        smtp.BeforeTicketSend = null;
        check(await db.GuestTickets.AsNoTracking().CountAsync(x => x.GuestId == main.Id || x.GuestId == noEmail.Id) == 2,
            "failed SMTP never rolls back saved PDFs before registration response or first download");
        main = await db.Guests.SingleAsync(x => x.Id == main.Id);
        check(main.Email == "updated@example.test" && main.Phone == "+79991234567" && main.InvitationEmail == "updated@example.test",
            "registration saves normalized contacts and updates the ticket delivery address");
        check((await service.GetPageAsync(code)).Email == "updated@example.test", "the original personal link stays valid after the guest changes their email");
        check(accepted.Registered && !accepted.TicketSent && accepted.DeliveryError is not null && main.Status == "invitation_accepted",
            "ticket SMTP failure preserves successful guest registration");
        var failedAttempt = await db.GuestMailAttempts.Include(x => x.Attachments).SingleAsync(x => x.GuestId == main.Id && x.MailType == "tickets");
        check(failedAttempt.Status == "error" && failedAttempt.CompletedAt.HasValue && failedAttempt.Attachments.Count == 2,
            "failed SMTP attempt and its exact PDF attachments survive the delivery transaction rollback");
        check(main.Name == "Новое ФИО гостя" && main.ConsentAcceptedAt.HasValue && main.ConsentDocumentId == updatedConsent.Id && main.ManagerApproved,
            "registration replaces the name and persists explicit consent with the document version");
        check(accepted.Tickets.Select(x => x.GuestId).ToHashSet().SetEquals([main.Id, noEmail.Id]), "main guest downloads only their own invitation and selected companions without email");
        var pdf = await service.GetPublicTicketAsync(code, main.Id);
        check(pdf.Length > 1000 && Encoding.ASCII.GetString(pdf, 0, 5) == "%PDF-", "backend creates a real downloadable PDF with template and QR");
        await Denied(() => service.GetPublicTicketAsync(code, ownEmail.Id), "main guest code cannot download companions with independent email");
        smtp.FailTickets = false;
        var retried = await service.RetryTicketsAsync(code);
        var ticketMessage = smtp.Messages.Last();
        check(await db.GuestMailAttempts.AnyAsync(x => x.GuestId == main.Id && x.MailType == "tickets" && x.Status == "accepted" && x.RetryOfId == failedAttempt.Id),
            "retry creates a new journal entry linked to the failed attempt instead of overwriting history");
        check(retried.TicketSent && ticketMessage.Email == "updated@example.test" && ticketMessage.Files.Count == 2,
            "ticket retry sends the main guest and selected email-less companion PDFs together");
        check(ticketMessage.Files.Any(x => x.Data.SequenceEqual(pdf)), "emailed invitation and downloaded invitation are the exact same PDF");
        var messagesBeforeRepeat = smtp.Messages.Count;
        await service.AcceptAsync(code, "Do not overwrite", true); await service.RetryTicketsAsync(code);
        check(smtp.Messages.Count == messagesBeforeRepeat && (await db.Guests.SingleAsync(x => x.Id == main.Id)).Name == "Новое ФИО гостя",
            "repeat confirmation preserves the registered name and does not resend delivered PDFs");
        var original = await db.GuestTickets.AsNoTracking().SingleAsync(t => t.GuestId == main.Id && t.IsCurrent);
        check(JsonSerializer.Deserialize<TicketStyle>(original.TemplateSnapshot) is { QrSize: 360, BackgroundSha256.Length: 64 },
            "first registration uses the latest style and stores the background digest");
        await db.TicketTemplates.Where(x => x.Id == activeStyle.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.QrSize, 320));
        await service.GetPageAsync(code);
        check((await service.GetPublicTicketAsync(code, main.Id)).SequenceEqual(pdf),
            "opening the page and downloading after an edit leave the issued PDF unchanged");
        smtp.FailTickets = true;
        check(!(await service.RetryTicketsAsync(code)).TicketSent && !(await service.GetPageAsync(code)).TicketSent,
            "an earlier success cannot hide failure to send an updated version");
        smtp.FailTickets = false;
        var replacement = await db.GuestTickets.AsNoTracking().SingleAsync(t => t.GuestId == main.Id && t.IsCurrent);
        check(replacement.Id != original.Id && !replacement.Data.SequenceEqual(pdf)
            && await db.GuestMailAttachments.AnyAsync(a => a.TicketId == original.Id && !a.Ticket!.IsCurrent && a.MailAttempt!.Status == "accepted"),
            "reissuing preserves the original attachment and delivery history");
        await service.RetryTicketsAsync(code);
        await service.RetryTicketsAsync(code);
        check(smtp.Messages.Count == messagesBeforeRepeat + 1 && smtp.Messages.Last().Files.Count == 2
            && smtp.Messages.Last().Files.Any(f => f.Data.SequenceEqual(replacement.Data))
            && await db.GuestTickets.CountAsync(t => t.GuestId == main.Id) == 2,
            "only one new family bundle is sent, reusing committed replacements after SMTP failure");
        var originalBackground = image.Data;
        await db.Images.Where(x => x.Id == image.Id).ExecuteUpdateAsync(s =>
            s.SetProperty(x => x.Data, originalBackground.Concat(new byte[] { 0 }).ToArray()));
        async Task<InvitationResponse> ConcurrentRetry()
        {
            await using var other = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(db.Database.GetConnectionString()).Options);
            var guard = new EventStateGuard(new EventRepository(other));
            var concurrent = new InvitationService(other, new PlacementService(other, permissions, guard),
                new GuestRepository(other), permissions, guard, smtp, new TicketRenderer(other), settings, NullLogger<InvitationService>.Instance);
            return await concurrent.RetryTicketsAsync(code);
        }
        var concurrentResults = await Task.WhenAll(ConcurrentRetry(), ConcurrentRetry());
        check(concurrentResults.All(r => r.TicketSent) && smtp.Messages.Count == messagesBeforeRepeat + 2
            && await db.GuestTickets.CountAsync(t => t.GuestId == main.Id) == 3,
            "parallel retries after changing background bytes under the same ID create and send one version");
        var later = await service.SendAsync(1, 1, Selection(excluded.Id));
        var companionPdf = await service.GetPublicTicketAsync(code, excluded.Id);
        check(later.CompanionCount == 1 && later.Errors.Count == 0 && smtp.Messages.Last().Files.Count == 1
            && smtp.Messages.Last().Files[0].Data.SequenceEqual(companionPdf), "new email-less companions are immediately sent to an already registered main guest without repeating old files");
        ownEmail = await db.Guests.SingleAsync(x => x.Id == ownEmail.Id);
        ownEmail.PlacementId = 1; ownEmail.PlacementSeatNumber = 9; await db.SaveChangesAsync();
        await service.DeclineAsync(ownCode); await service.DeclineAsync(ownCode);
        check(ownEmail.Status == "invitation_declined" && ownEmail.ManagerApproved && ownEmail.PlacementId is null,
            "guest decline releases the seat while preserving manager approval");
        check((await service.GetTicketAsync(1, ownEmail.Id, 1, null)).Length > 1000, "internally a manager-approved guest can download their invitation after declining");
        await Denied(() => service.AcceptAsync(ownCode, "Wrong second response", true), "a final decline cannot be reversed by replaying accept on the same code");
        check(await db.GuestDecisions.CountAsync(x => x.GuestId == ownEmail.Id && x.Action == "invitation_declined") == 1, "repeated decline is idempotent and does not duplicate the audit");
        var repeatSend = await service.SendAsync(1, 1, Selection(main.Id));
        check(repeatSend.SentCount == 0 && repeatSend.Errors.Count == 1, "repeating an invite for a registered guest does not send another letter");
        var failed = NewGuest("Failed recipient", "failed@example.test"); var failedChild = NewGuest("Failed child", null, failed);
        db.AddRange(failed, failedChild); await db.SaveChangesAsync(); smtp.FailLetters = true;
        var failure = await service.SendAsync(1, 1, Selection(failed.Id) with { IncludeCompanions = true });
        db.ChangeTracker.Clear();
        check(failure.SentCount == 0 && failure.CompanionCount == 0 && await db.Guests.Where(x => x.Id == failed.Id || x.Id == failedChild.Id).AllAsync(x => x.Status == "approved" && x.InvitationTokenHash == null),
            "initial SMTP failure leaves main guest and email-less companions approved without issuing usable codes");
        smtp.FailLetters = false;
        await service.SendAsync(1, 1, Selection(failed.Id) with { IncludeCompanions = true });
        var failedCode = Code("failed@example.test");
        await service.DeclineAsync(failedCode);
        var repeatedPreview = await service.PreviewAsync(1, 1, Selection(failed.Id) with { IncludeCompanions = true });
        check(repeatedPreview.EmailCount == 1 && repeatedPreview.CompanionCount == 1 && repeatedPreview.Guests.All(x => x.Error is null),
            "family resend preview includes previously invited email-less companions only when selected again");
        await service.SendAsync(1, 1, Selection(failed.Id));
        var reducedPacket = await service.AcceptAsync(Code("failed@example.test"), "Changed family selection", true);
        check(reducedPacket.Tickets.Count == 1 && reducedPacket.Tickets[0].GuestId == failed.Id
            && (await db.Guests.SingleAsync(x => x.Id == failedChild.Id)).DeliveryOwnerGuestId == null,
            "resending a main invitation never leaks previously selected companions excluded from the new selection");
        await service.DeclineAsync(Code("failed@example.test"));
        check((await db.Guests.SingleAsync(x => x.Id == failed.Id)).Status == "invitation_declined"
            && (await service.GetTicketAsync(1, failed.Id, 1, null)).Length > 1000,
            "guest can decline after registering while internal invitation download remains available");
        var resend = await service.SendAsync(1, 1, Selection(ownEmail.Id));
        check(resend.SentCount == 1 && Code("companion@example.test") != ownCode, "new invitation after decline rotates the personal code");
        await Denied(() => service.GetPageAsync(ownCode), "superseded invitation code is invalid");
        var newOwnCode = Code("companion@example.test");
        await db.Guests.Where(x => x.Id == ownEmail.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Email, "changed@example.test")); db.ChangeTracker.Clear();
        await Denied(() => service.GetPageAsync(newOwnCode), "personal code is bound to the original recipient email");
        await db.Events.Where(x => x.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsArchived, true)); db.ChangeTracker.Clear();
        await Denied(() => service.GetPageAsync(code), "archived event rejects public registration links");
        check((await service.GetTicketAsync(1, main.Id, 1, null)).Length > 1000, "archived event still permits internal download of a manager-approved invitation");
        await db.Events.Where(x => x.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsArchived, false)); db.ChangeTracker.Clear();
        var lifecycle = new GuestService(placement, new GuestRepository(db), new GroupRepository(db), new CategoryRepository(db), new TagRepository(db), permissions,
            new UserRepository(db), new EventStateGuard(new EventRepository(db)), new EventLogService(new EventLogRepository(db), new UserRepository(db)), service);
        await lifecycle.RejectGuestAsync(main.Id, 1);
        check(await db.Guests.Where(x => x.Id == main.Id || x.ParentGuestId == main.Id).AllAsync(x => x.Status == "rejected" && !x.ManagerApproved && x.InvitationTokenHash == null),
            "manager rejection revokes family approval and personal codes independently of guest response");
        await Denied(() => service.GetTicketAsync(1, main.Id, 1, null), "manager rejection blocks internal invitation download");
        await Denied(() => service.GetPageAsync(code), "manager rejection invalidates the public invitation link");
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.Request.Scheme = "https"; http.Request.Host = new Microsoft.AspNetCore.Http.HostString("events.test");
        http.Request.Headers.Referer = "https://events.test/events/1/guests";
        var withoutSmtp = new InvitationService(db, placement, new GuestRepository(db), permissions, new EventStateGuard(new EventRepository(db)), smtp,
            new TicketRenderer(db), new ConfigurationBuilder().Build(), NullLogger<InvitationService>.Instance,
            new Microsoft.AspNetCore.Http.HttpContextAccessor { HttpContext = http });
        var templateId = await db.TicketTemplates.Where(x => x.EventId == 1 && x.IsDefault).Select(x => x.Id).SingleAsync();
        check((await withoutSmtp.GetTicketAsync(1, failed.Id, 1, templateId)).Length > 1000, "internal approved invitation download works without SMTP configuration using the current site URL");
        var readPermissions = Stub<IPermissionService>.Create((method, args) => method.Name == "GetUserGroupInEventAsync"
            ? Task.FromResult<long?>((long)args![1]! == 1 ? 2 : null) : throw new Exception("Template read must not require administrative permissions"));
        var templateController = new Api.Controllers.TicketTemplatesController(db, new EventStateGuard(new EventRepository(db)), readPermissions)
        {
            ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext {
                User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([
                    new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, "1")], "test")) } }
        };
        check((await templateController.List(1)).Result is Microsoft.AspNetCore.Mvc.OkObjectResult, "event members can select invitation PDF templates without create_event permission");
        check((await templateController.List(2)).Result is Microsoft.AspNetCore.Mvc.StatusCodeResult { StatusCode: 403 }, "PDF template lists remain inaccessible outside event membership");
        var inviteController = new Api.Controllers.GuestsController(lifecycle) { ControllerContext = templateController.ControllerContext };
        var beforeCrossEvent = smtp.Messages.Count;
        check((await inviteController.InviteGuest(2, failed.Id)).Result is Microsoft.AspNetCore.Mvc.NotFoundResult && smtp.Messages.Count == beforeCrossEvent,
            "single invitation endpoint rejects a guest from a different event before sending email");
        var contacts = await lifecycle.CreateGuestWithCompanionsAsync(1, 1, "Family contacts", "family@example.test", null, 2, 1, [],
            [("Email companion", 2, 1), ("No-email companion", 2, 1)], companionEmails: ["child@example.test", null]);
        check(contacts.Companions[0].Email == "child@example.test" && contacts.Companions[1].Email is null,
            "combined guest creation persists independent optional companion email addresses");
        var contactInputs = contacts.Companions.Select(x => ((long?)x.Id, x.Name, x.GroupId, (long?)1)).ToArray();
        var updatedContacts = await lifecycle.SaveCompanionsAsync(contacts.Guest.Id, 1, contactInputs, ["changed-child@example.test", ""]);
        check(updatedContacts[0].Email == "changed-child@example.test" && updatedContacts[1].Email is null,
            "editing companion forms updates email and normalizes an empty email to no individual recipient");
        await Denied(() => lifecycle.SaveCompanionsAsync(contacts.Guest.Id, 1, contactInputs, ["do-not-save@example.test", "invalid-address"]),
            "invalid companion email rejects the complete companion save");
        db.ChangeTracker.Clear();
        check((await db.Guests.SingleAsync(x => x.Id == updatedContacts[0].Id)).Email == "changed-child@example.test",
            "a later invalid companion email rolls back earlier email changes in the same form");
        var tools = new AssistantTools(db, Stub<IUserService>.Create((_, _) => throw new Exception("No membership query is needed for public documentation")), permissions);
        var help = JsonSerializer.SerializeToElement(await tools.ExecuteAsync("get_invitation_workflow", JsonSerializer.Deserialize<JsonElement>("{}"), 1, null, default));
        var documentation = help.GetProperty("content").GetString()!;
        check(documentation.Contains("Сопровождающие") && documentation.Contains("Smtp__PublicBaseUrl") && documentation.Contains("Consent=true") && documentation.Contains("отказ")
            && documentation.Contains("## Частые вопросы"), "AIMode reads the complete embedded invitation documentation without requiring an event");
        check(documentation.Contains("# Хранение людей, участий и истории отправок") && documentation.Contains("event_guest_mail_attempts") && documentation.Contains("event_guest_mail_attachments")
            && documentation.Contains("guest_id указывает на guests.id"), "AIMode receives the complete embedded storage architecture together with invitation rules");
        foreach (var question in new[] { "Чем отличаются guests и event_guests?", "Как хранится история отправок?", "Где хранится согласие человека?", "Как работает общая карточка человека?" })
            check(AssistantReadIntent.Select([new AssistantMessage("user", question)], false)?.Name == "get_invitation_workflow", "storage explanations force the embedded architecture source: " + question);
        check(AssistantReadIntent.Select([new AssistantMessage("user", "Почему после отказа гостя можно скачать приглашение?")], false)?.Name == "get_invitation_workflow",
            "invitation how-to questions force the documentation tool before the model answers");
        check(documentation.Contains("## Пошаговый процесс и порядок смены статусов")
            && documentation.Contains("| Отправить письмо-приглашение |")
            && documentation.Contains("Транзакция фиксируется целиком")
            && documentation.Contains("TicketSentAt фиксирует доставку его PDF, а не его личное подтверждение"),
            "AIMode receives the status transition table, committed PDF order and independent companion response rules");
        foreach (var question in new[] {
            "Расскажи процесс отправки письма-приглашения вместе с порядком смены статусов",
            "Порядок смены статусов при отправке приглашений",
            "Последовательность отправки письма-приглашения",
            "Какой статус после отправки приглашения?",
            "Что делает кнопка пригласить?",
            "Когда PDF сохраняется в базе и что будет, если письмо с ним не отправится?"
        })
            check(AssistantReadIntent.Select([new AssistantMessage("user", question)], false)?.Name == "get_invitation_workflow",
                "invitation workflow documentation is mandatory for: " + question);
        foreach (var question in new[] { "Как это работает?", "А в каком порядке меняются статусы?" })
            check(AssistantReadIntent.Select([new AssistantMessage("user", "Расскажи об отправке приглашений"), new AssistantMessage("assistant", "Сейчас объясню."), new AssistantMessage("user", question)], false)?.Name == "get_invitation_workflow",
                "invitation explanation follow-up retains its documented subject: " + question);
        check(AssistantReadIntent.Select([new AssistantMessage("user", "Как это работает?")], false) is null,
            "ambiguous explanation without invitation context does not assume an invitation workflow");
        check(AssistantReadIntent.Select([new AssistantMessage("user", "Как работают приглашения?"), new AssistantMessage("user", "Покажи список гостей")], true)?.Name == "list_guests",
            "invitation explanation history does not override a subsequent guest data request");
    }
}
