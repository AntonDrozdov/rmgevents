using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Application.Entities;
using Application.Repositories;
using Application.Services;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Http;

namespace Infrastructure.Services;

public sealed partial class InvitationService(ApplicationDbContext db, PlacementService placements, IGuestRepository guests,
    IPermissionService permissions, IEventStateGuard guard, IEmailSender mail, ITicketRenderer renderer,
    IConfiguration config, ILogger<InvitationService> logger, IHttpContextAccessor? httpContext = null, MailQueue? queue = null) : IInvitationService
{
    private sealed record PageSnapshot(InvitationTemplate Template, long ConsentDocumentId);
    public static bool IsApproved(Guest guest) => guest.ManagerApproved || guest.Status is "approved" or "invited";
    public static bool ValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        email = email.Trim();
        return email.Length <= 255 && !email.Any(value => char.IsControl(value) || char.IsWhiteSpace(value))
            && email.Count(value => value == '@') == 1 && email.IndexOf('@') > 0 && email[^1] != '@'
            && MimeKit.MailboxAddress.TryParse(email, out var address) && address.Address.Equals(email, StringComparison.OrdinalIgnoreCase);
    }
    public static string ValidateName(string? name)
    {
        name = name?.Trim();
        if (name is null || name.Length is < 2 or > 255 || name.Any(char.IsControl))
            throw new InvalidOperationException("Укажите ФИО длиной от 2 до 255 символов без управляющих символов.");
        return name;
    }
    private string BaseUrl(bool allowCurrentSite = false)
    {
        var value = config["Smtp:PublicBaseUrl"]?.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(value) && allowCurrentSite && httpContext?.HttpContext?.Request is { } request)
        {
            var scheme = request.Headers["X-Forwarded-Proto"].FirstOrDefault() is "https" ? "https" : request.Scheme;
            value = $"{scheme}://{request.Host}";
            if (Uri.TryCreate(request.Headers.Referer.FirstOrDefault(), UriKind.Absolute, out var referer)
                && referer.Scheme is "http" or "https" && referer.Host.Equals(request.Host.Host, StringComparison.OrdinalIgnoreCase))
                value = referer.GetLeftPart(UriPartial.Authority);
        }
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(uri.UserInfo))
            throw new InvalidOperationException("Укажите публичный адрес приложения в Smtp__PublicBaseUrl файла env/.env.smtp.");
        return value!;
    }
    private static string Hash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
    private async Task<Guest> Resolve(string code)
    {
        if (!Regex.IsMatch(code ?? "", "\\A[0-9A-Fa-f]{64}\\z")) throw new InvalidOperationException("Ссылка приглашения недействительна.");
        var hash = Hash(code!);
        var guest = await db.Guests.Include(x => x.Event).Include(x => x.ParentGuest)
            .SingleOrDefaultAsync(x => x.InvitationTokenHash == hash);
        if (guest is null || !IsApproved(guest) || guest.Status == "rejected" || guest.ParentGuest?.Status == "rejected"
            || (guest.ParentGuestId.HasValue && guest.ParentGuest is null)
            || guest.ParentGuest?.IsDeleted == true || guest.Event?.IsArchived != false
            || !string.Equals(guest.Email?.Trim(), guest.InvitationEmail, StringComparison.OrdinalIgnoreCase)
            || guest.InvitationSentAt is null)
            throw new InvalidOperationException("Ссылка приглашения недействительна или согласование отозвано.");
        return guest;
    }
    private async Task CheckAccess(long eventId, long loginId)
    {
        await guard.EnsureActiveAsync(eventId);
        if (!await permissions.HasPermissionAsync(loginId, eventId, "create_guest")
            || !(await permissions.GetUserGroupInEventAsync(loginId, eventId)).HasValue)
            throw new UnauthorizedAccessException("Нет права приглашать гостей.");
    }
    private async Task<List<Guest>> Selected(long eventId, long loginId, GuestSelection selection)
    {
        await CheckAccess(eventId, loginId);
        var selected = await guests.GetForBulkAsync(eventId, selection);
        if (selected.Count is < 1 or > 200) throw new InvalidOperationException("Выберите от 1 до 200 гостей вместе с нужными сопровождающими.");
        return selected;
    }
    private async Task<string?> Error(Guest guest, long loginId, HashSet<long> selected)
    {
        var group = await permissions.GetUserGroupInEventAsync(loginId, guest.EventId);
        if (!group.HasValue || !await permissions.IsGroupInUserScopeAsync(guest.EventId, guest.GroupId, group.Value)) return "Гость вне доступной группы";
        var parent = guest.ParentGuestId.HasValue ? await db.Guests.SingleOrDefaultAsync(x => x.Id == guest.ParentGuestId) : null;
        var familyReinvite = string.IsNullOrWhiteSpace(guest.Email) && guest.Status == "invited"
            && parent is not null && selected.Contains(parent.Id) && parent.Status is "approved" or "invitation_declined";
        var repeatEmail = guest.Status == "invited" && !string.IsNullOrWhiteSpace(guest.Email);
        if (guest.IsDeleted || !IsApproved(guest) || (guest.Status is not ("approved" or "invitation_declined") && !familyReinvite && !repeatEmail)) return "Требуется действующее согласование и статус «Согласован», «Приглашён» или «Отказался от приглашения»";
        if (parent?.Status == "rejected" || (guest.ParentGuestId.HasValue && parent is null)) return "Согласование основного гостя отозвано";
        if (!string.IsNullOrWhiteSpace(guest.Email)) return ValidEmail(guest.Email) ? null : "Некорректный email";
        if (!guest.ParentGuestId.HasValue) return "Для основного гостя обязателен email";
        if (parent is null || !IsApproved(parent) || !ValidEmail(parent.Email)) return "Основной гость должен быть согласован и иметь email";
        if (!selected.Contains(parent.Id) && parent.Status is not ("invited" or "invitation_accepted")) return "Выделите также основного гостя с email";
        return null;
    }
    public async Task<InvitationPreview> PreviewAsync(long eventId, long loginId, GuestSelection selection)
    {
        var selected = await Selected(eventId, loginId, selection);
        var ids = selected.Select(x => x.Id).ToHashSet();
        var rows = new List<InvitationRow>();
        foreach (var guest in selected)
            rows.Add(new(guest.Id, guest.Name, guest.Email, guest.ParentGuestId,
                string.IsNullOrWhiteSpace(guest.Email) ? "main_guest" : "email", await Error(guest, loginId, ids)));
        return new(rows, rows.Count(x => x.Error is null && x.Delivery == "email"), rows.Count(x => x.Error is null && x.Delivery == "main_guest"));
    }
    public Task<InvitationSendResult> SendAsync(long eventId, long loginId, GuestSelection selection, CancellationToken ct = default, bool bulk = false)
        => SendCore(eventId, loginId, selection, ct, bulk, null);

    private async Task<InvitationSendResult> SendCore(long eventId, long loginId, GuestSelection selection, CancellationToken ct, bool bulk, MailExecution? execution)
    {
        await CheckAccess(eventId, loginId);
        mail.ValidateConfiguration(); var baseUrl = BaseUrl();
        var emailTemplate = await db.InvitationTemplates.AsNoTracking().SingleOrDefaultAsync(x => x.EventId == eventId && x.Kind == "email" && x.IsDefault)
            ?? throw new InvalidOperationException("Создайте и выберите шаблон письма-приглашения.");
        var pageTemplate = await db.InvitationTemplates.AsNoTracking().SingleOrDefaultAsync(x => x.EventId == eventId && x.Kind == "page" && x.IsDefault)
            ?? throw new InvalidOperationException("Создайте и выберите шаблон страницы-приглашения.");
        var document = await db.ConsentDocuments.Where(x => x.EventId == null).OrderByDescending(x => x.Id).Select(x => (long?)x.Id).FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("Загрузите PDF-документ согласия на дашборде в разделе «Общие настройки».");
        var ticket = await DefaultTicket(eventId);
        var selected = await Selected(eventId, loginId, selection);
        var ids = selected.Select(x => x.Id).ToHashSet();
        var errors = new List<string>(); var sent = 0; var attached = 0;
        var actor = await db.Users.Include(x => x.Role).SingleAsync(x => x.LoginId == loginId && x.EventId == eventId);
        if (queue != null && execution == null) return await QueueInvitations(selected, actor, bulk, ct);
        if (execution != null)
            selected = selected.Where(x => x.Id == execution.Job.EventGuestId ||
                (x.ParentGuestId == execution.Job.EventGuestId && string.IsNullOrWhiteSpace(x.Email))).ToList();
        var eventName = await db.Events.Where(x => x.Id == eventId).Select(x => x.Name).SingleAsync();
        foreach (var selectedGuest in selected.Where(x => !string.IsNullOrWhiteSpace(x.Email)))
        {
            try
            {
                await CheckAccess(eventId, loginId);
                var guest = await db.Guests.SingleAsync(x => x.Id == selectedGuest.Id);
                var error = await Error(guest, loginId, ids);
                if (error is not null) throw new InvalidOperationException(error);
                var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                var url = $"{baseUrl}/approve/{code}";
                var text = emailTemplate.Text.Replace("{eventName}", eventName);
                var files = new List<MailFile>();
                var background = "";
                if (emailTemplate.BackgroundImageId.HasValue)
                {
                    var image = await db.Images.AsNoTracking().SingleAsync(x => x.Id == emailTemplate.BackgroundImageId);
                    files.Add(new(image.FileName, image.ContentType, image.Data, "invitation-background"));
                    background = "background-image:url('cid:invitation-background');background-size:cover;background-position:center;";
                }
                var textParts = emailTemplate.Text.Split("{eventName}", 2, StringSplitOptions.None);
                var introduction = textParts[0].TrimEnd(' ', '\r', '\n', '«', '“', '"');
                var conclusion = textParts.Length > 1 ? textParts[1].TrimStart(' ', '\r', '\n', '»', '”', '"').Replace("{eventName}", eventName) : "";
                var headingHtml = $"<div style=\"font-size:{Math.Min(emailTemplate.FontSize, 24)}px;white-space:pre-line\">{WebUtility.HtmlEncode(introduction).Replace("\n", "<br>")}</div><div style=\"margin-top:12px;font-size:{Math.Max(emailTemplate.FontSize * 1.2, 24)}px;font-weight:1000;text-shadow:.4px 0 currentColor,-.4px 0 currentColor\">{WebUtility.HtmlEncode(eventName)}</div>";
                if (!string.IsNullOrEmpty(conclusion)) headingHtml += $"<div style=\"margin-top:12px\">{WebUtility.HtmlEncode(conclusion).Replace("\n", "<br>")}</div>";
                var html = $"<html><body style=\"font-family:Inter,ui-sans-serif,system-ui,-apple-system,BlinkMacSystemFont,&#39;Segoe UI&#39;,sans-serif\"><table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" width=\"720\" height=\"640\" align=\"center\" style=\"width:100%;max-width:720px;height:640px;margin:auto;{background}\"><tr><td align=\"center\" valign=\"middle\" style=\"padding:40px\"><div style=\"padding:48px;border-radius:20px;background:rgba(255,255,255,.97);box-shadow:0 16px 60px #15264124;text-align:center;color:{emailTemplate.TextColor};font-size:{emailTemplate.FontSize}px;line-height:1.5;overflow-wrap:anywhere\">{headingHtml}<p style=\"text-align:center;margin:20px 0 0\"><a style=\"display:inline-block;min-width:140px;padding:12px 24px;margin:4px;text-align:center;line-height:1.5;border-radius:6px;background:#292962;color:white;text-decoration:none\" href=\"{WebUtility.HtmlEncode(url)}\">Принять</a> <a style=\"display:inline-block;min-width:140px;padding:12px 24px;margin:4px;text-align:center;line-height:1.5;border-radius:6px;background:#eee;color:#222;text-decoration:none\" href=\"{WebUtility.HtmlEncode(url + "?action=decline")}\">Отклонить</a></p></div></td></tr></table></body></html>";
                if (execution != null && guest.Email!.Trim() != execution.Job.RecipientEmail)
                    throw new InvalidOperationException("Email изменён.");
                await new GuestMailDelivery(db, mail, execution).SendAsync(guest.Id, actor.Id, "invitation", guest.Email!.Trim(), $"Приглашение на мероприятие «{eventName}»", $"{text}\nПринять: {url}\nОтклонить: {url}?action=decline", html, files, [], ct);
                var didSend = await placements.GuestTransaction(selectedGuest.Id, async () =>
                {
                    if (await Error(guest, loginId, ids) != null || (execution != null && guest.Email?.Trim() != execution.Job.RecipientEmail))
                        throw new InvalidOperationException("Данные гостя изменились во время отправки.");
                    if (!guest.ParentGuestId.HasValue && guest.Status != "invited")
                    {
                        var previousFamily = await db.Guests.Where(x => x.ParentGuestId == guest.Id && x.DeliveryOwnerGuestId == guest.Id).ToListAsync();
                        foreach (var companion in previousFamily)
                        {
                            companion.DeliveryOwnerGuestId = null;
                            if (companion.Status == "invited" && string.IsNullOrWhiteSpace(companion.Email))
                            {
                                companion.Status = "approved"; companion.InvitationSentAt = null; companion.TicketSentAt = null;
                            }
                        }
                    }
                    guest.InvitationTokenHash = Hash(code); guest.InvitationEmail = guest.Email.Trim();
                    guest.InvitationPageSnapshot = JsonSerializer.Serialize(new PageSnapshot(pageTemplate, document));
                    guest.InvitationTicketSnapshot = JsonSerializer.Serialize(ticket);
                    guest.InvitationSentAt = DateTimeOffset.UtcNow; guest.InvitationResponseAt = null;
                    guest.TicketSentAt = null;
                    guest.Status = "invited"; guest.ManagerApproved = true;
                    await db.GuestTickets.Where(x => x.GuestId == guest.Id && x.IsCurrent).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsCurrent, false));
                    Audit(guest, "invited", actor.Id, actor.Name + " " + actor.Surname, "Письмо-приглашение передано SMTP-серверу");
                    await db.SaveChangesAsync();
                    if (execution != null)
                    {
                        foreach (var child in selected.Where(x => x.ParentGuestId == guest.Id && string.IsNullOrWhiteSpace(x.Email)))
                        {
                            try { await AttachCompanion(child.Id, actor, ids, ct, guest.Id); }
                            catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
                            { logger.LogWarning("Companion {GuestId} is no longer eligible", child.Id); }
                        }
                        await execution.Complete();
                    }
                    return true;
                });
                if (didSend) sent++;
            }
            catch (Exception ex) when (execution == null && ex is not OperationCanceledException)
            {
                logger.LogWarning("Invitation delivery failed for guest {GuestId}: {ErrorType}", selectedGuest.Id, ex.GetType().Name);
                errors.Add($"{selectedGuest.Name}: письмо не отправлено. {SafeError(ex)}");
                db.ChangeTracker.Clear();
            }
        }
        if (execution != null)
        {
            if (sent == 0) throw new InvalidOperationException("Гость недоступен.");
            return new(sent, attached, errors);
        }
        foreach (var selectedGuest in selected.Where(x => string.IsNullOrWhiteSpace(x.Email)))
        {
            try
            {
                await AttachCompanion(selectedGuest.Id, actor, ids, ct);
                attached++;
            }
            catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
            { errors.Add($"{selectedGuest.Name}: {ex.Message}"); db.ChangeTracker.Clear(); }
        }
        var acceptedOwners = await db.Guests.Where(x => x.EventId == eventId && x.Status == "invitation_accepted"
            && db.Guests.Any(child => ids.Contains(child.Id) && child.DeliveryOwnerGuestId == x.Id && child.TicketSentAt == null)).Select(x => x.Id).ToListAsync();
        foreach (var owner in acceptedOwners)
        {
            var result = await DeliverTickets(owner, ct);
            if (result.DeliveryError is not null) errors.Add(result.DeliveryError);
        }
        return new(sent, attached, errors);
    }
    private async Task AttachCompanion(long childId, User actor, HashSet<long> ids, CancellationToken ct, long? expectedOwner = null)
    {
        await placements.GuestTransaction(childId, async () =>
        {
            await CheckAccess(actor.EventId, actor.LoginId);
            var guest = await db.Guests.SingleAsync(x => x.Id == childId);
            if (!string.IsNullOrWhiteSpace(guest.Email) || guest.EventId != actor.EventId || (expectedOwner.HasValue && guest.ParentGuestId != expectedOwner))
                throw new InvalidOperationException("Состав сопровождающих изменился.");
            var error = await Error(guest, actor.LoginId, ids);
            if (error is not null) throw new InvalidOperationException(error);
            var parent = await db.Guests.SingleAsync(x => x.Id == guest.ParentGuestId);
            if (parent.Status is not ("invited" or "invitation_accepted")) throw new InvalidOperationException("Письмо основному гостю не отправлено");
            guest.DeliveryOwnerGuestId = parent.Id; guest.InvitationTicketSnapshot = parent.InvitationTicketSnapshot ?? JsonSerializer.Serialize(await DefaultTicket(actor.EventId));
            guest.Status = "invited"; guest.ManagerApproved = true; guest.InvitationSentAt = DateTimeOffset.UtcNow; guest.TicketSentAt = null;
            await db.GuestTickets.Where(x => x.GuestId == guest.Id && x.IsCurrent).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsCurrent, false));
            Audit(guest, "invited", actor.Id, actor.Name + " " + actor.Surname, "Приглашение будет передано основному гостю");
            await db.SaveChangesAsync(); return true;
        });
    }
    private static string SafeError(Exception ex) => ex is InvalidOperationException ? ex.Message : "Проверьте SMTP-настройки и повторите отправку.";
    private async Task<TicketStyle> DefaultTicket(long eventId)
    {
        var item = await db.TicketTemplates.AsNoTracking().SingleOrDefaultAsync(x => x.EventId == eventId && x.IsDefault)
            ?? throw new InvalidOperationException("Выберите шаблон приглашения.");
        return new(item.Id, item.BackgroundImageId, item.QrX, item.QrY, item.QrSize, item.QrRadius);
    }
    private void Audit(Guest guest, string action, long? userId, string name, string title)
    {
        db.GuestDecisions.Add(new GuestDecision { GuestId = guest.Id, ActorUserId = userId, ActorName = name, Action = action, InitiatorKind = userId is null ? "guest" : "employee", CreatedAt = DateTimeOffset.UtcNow });
        db.EventLogs.Add(new EventLog { EventId = guest.EventId, UserId = userId, ActorName = name, ActorRoleName = userId is null ? "Гость" : null,
            Action = action, EntityType = "Guest", EntityId = guest.Id, Title = title,
            Description = $"Гость: {guest.Name}" + (action == "invitation_accepted" ? $". Версия документа согласия: {guest.ConsentDocumentId}. Согласие: true" : ""), CreatedAt = DateTimeOffset.UtcNow });
    }
    private async Task<List<Guest>> Bundle(Guest owner) => await db.Guests.Where(x => x.EventId == owner.EventId
        && (x.Id == owner.Id || (x.DeliveryOwnerGuestId == owner.Id && x.ParentGuestId == owner.Id && (x.Email == null || x.Email.Trim() == "")))
        && (x.ManagerApproved || x.Status == "approved" || x.Status == "invited") && x.Status != "rejected").OrderBy(x => x.Id).ToListAsync();
    public async Task<InvitationPage> GetPageAsync(string code)
    {
        var guest = await Resolve(code);
        var template = await db.InvitationTemplates.AsNoTracking().SingleOrDefaultAsync(x =>
            x.EventId == guest.EventId && x.Kind == "page" && x.IsDefault)
            ?? throw new InvalidOperationException("Шаблон страницы приглашения не настроен.");
        List<Guest> bundle = guest.Status == "invitation_accepted" ? await Bundle(guest) : [];
        var tickets = bundle.Select(x => new InvitationTicket(x.Id, x.Name)).ToList();
        var sent = bundle.Count > 0 && await AllSent(guest, bundle);
        var documentId = await CurrentConsentId();
        return new(guest.Event!.Name, guest.Name, guest.Status, template, documentId, sent, tickets,
            guest.ConsentAcceptedAt is null || guest.ConsentDocumentId != documentId,
            guest.Person.Surname, guest.Person.FirstName, guest.Person.Patronymic, guest.Email, guest.Phone);
    }
    private async Task<long> CurrentConsentId() =>
        await db.ConsentDocuments.Where(x => x.EventId == null).OrderByDescending(x => x.Id)
            .Select(x => (long?)x.Id).FirstOrDefaultAsync()
        ?? throw new InvalidOperationException("Документ согласия не настроен.");

    public async Task<ConsentDocument> GetConsentAsync(string code)
    {
        await Resolve(code);
        var documentId = await CurrentConsentId();
        return await db.ConsentDocuments.AsNoTracking().SingleAsync(x => x.Id == documentId);
    }
    public async Task<InvitationResponse> AcceptAsync(string code, string name, bool consent, CancellationToken ct = default, long? consentDocumentId = null, GuestNameParts? nameParts = null, string? email = null, string? phone = null)
    {
        email = email?.Trim();
        phone = phone?.Trim();
        if (email is not null && (email.Length > 255 || !ValidEmail(email)))
            throw new InvalidOperationException("Укажите корректный email.");
        if (phone is not null && (phone.Length > 20 || phone.Any(char.IsControl)))
            throw new InvalidOperationException("Телефон должен содержать не более 20 символов без управляющих символов.");
        if (nameParts is not null)
        {
            if (string.IsNullOrWhiteSpace(nameParts.Surname) || string.IsNullOrWhiteSpace(nameParts.FirstName))
                throw new InvalidOperationException("Укажите фамилию и имя.");
            var person = new GuestPerson();
            person.SetName(nameParts);
            name = person.Name;
        }
        name = ValidateName(name); var found = await Resolve(code); var created = false;
        InvitationResponse? queued = null;
        await placements.GuestTransaction(found.Id, async () =>
        {
            var guest = await Resolve(code);
            if (guest.Status == "invitation_accepted")
            {
                return true;
            }
            if (guest.Status != "invited") throw new InvalidOperationException("Ответ на приглашение уже сохранён.");
            var currentDocument = await CurrentConsentId();
            if (guest.ConsentAcceptedAt is null || guest.ConsentDocumentId != currentDocument)
            {
                if (consentDocumentId.HasValue && consentDocumentId != currentDocument) throw new InvalidOperationException("Документ согласия обновлён. Обновите страницу и ознакомьтесь с новой версией.");
                if (!consent) throw new InvalidOperationException("Необходимо согласие на обработку персональных данных.");
                guest.ConsentAcceptedAt = DateTimeOffset.UtcNow; guest.ConsentDocumentId = currentDocument;
            }
            if (nameParts is null) guest.Name = name;
            else guest.Person.SetName(nameParts);
            if (email is not null)
            {
                guest.Email = email;
                guest.InvitationEmail = email;
            }
            if (phone is not null) guest.Phone = string.IsNullOrEmpty(phone) ? null : phone;
            guest.Status = "invitation_accepted"; guest.InvitationResponseAt = DateTimeOffset.UtcNow;
            Audit(guest, "invitation_accepted", null, name, "Гость принял приглашение и дал согласие на обработку персональных данных");
            // Commit the complete downloadable bundle together with registration, before SMTP.
            await PrepareTickets(await Bundle(guest), ct);
            await db.SaveChangesAsync();
            if (queue != null) queued = await QueueTickets(guest, ct);
            created = true; return true;
        });
        if (queued != null) return queued;
        if (created) return await DeliverTickets(found.Id, ct, prepared: true);
        var current = await Resolve(code);
        var bundle = await Bundle(current);
        return new(true, await AllSent(current, bundle), null, bundle.Select(x => new InvitationTicket(x.Id, x.Name)).ToList());
    }
    public async Task DeclineAsync(string code)
    {
        var found = await Resolve(code);
        await placements.GuestTransaction(found.Id, async () =>
        {
            var guest = await Resolve(code);
            if (guest.Status == "invitation_declined") return true;
            if (guest.Status is not ("invited" or "invitation_accepted")) throw new InvalidOperationException("Ответ на приглашение уже сохранён.");
            guest.Status = "invitation_declined"; guest.InvitationResponseAt = DateTimeOffset.UtcNow;
            guest.PlacementId = null; guest.PlacementSeatNumber = null;
            Audit(guest, "invitation_declined", null, guest.Name, "Гость отказался от участия, согласование менеджера сохранено");
            await db.SaveChangesAsync(); return true;
        });
    }
    public async Task<InvitationResponse> RetryTicketsAsync(string code, CancellationToken ct = default)
    {
        var guest = await Resolve(code);
        if (guest.Status != "invitation_accepted") throw new InvalidOperationException("Сначала подтвердите участие.");
        if (queue != null) return await QueueTickets(guest, ct);
        return await DeliverTickets(guest.Id, ct, manual: true);
    }
    private async Task<InvitationResponse> DeliverTickets(long ownerId, CancellationToken ct, bool prepared = false, bool manual = false, MailExecution? execution = null)
    {
        // Persist PDFs independently of delivery, including companions added after registration.
        // A subsequent SMTP rollback must never remove files offered for download.
        if (!prepared) await placements.GuestTransaction(ownerId, async () =>
        {
            var owner = await db.Guests.Include(x => x.Event).SingleAsync(x => x.Id == ownerId);
            if (owner.Status != "invitation_accepted" || !IsApproved(owner) || owner.Event!.IsArchived
                || !string.Equals(owner.Email?.Trim(), owner.InvitationEmail, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Регистрация недоступна или email изменён.");
            await PrepareTickets(await Bundle(owner), ct);
            return true;
        });
        try
        {
            var owner = await db.Guests.Include(x => x.Event).SingleAsync(x => x.Id == ownerId);
            if (owner.Status != "invitation_accepted" || !IsApproved(owner) || owner.Event!.IsArchived
                || !string.Equals(owner.Email?.Trim(), owner.InvitationEmail, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Регистрация недоступна или email изменён.");
            var bundle = await Bundle(owner);
            var pending = await PendingTickets(owner, bundle).OrderBy(t => t.GuestId).ToListAsync(ct);
            if (pending.Count > 0)
            {
                var ticketIds = pending.Select(t => t.Id).ToArray();
                if (!manual && await db.GuestMailAttempts.AnyAsync(a => a.GuestId == ownerId
                    && (a.Status == "unknown" || a.Status == "sending")
                    && a.Attachments.Any(f => ticketIds.Contains(f.TicketId)), ct))
                    throw new InvalidOperationException("Результат предыдущей отправки неизвестен.");
                var recipients = bundle.ToDictionary(x => x.Id);
                var files = pending.Select(t => new MailFile(
                    InvitationFileName.Create(owner.Event.Name, recipients[t.GuestId].Name), "application/pdf", t.Data)).ToList();
                await new GuestMailDelivery(db, mail, execution).SendAsync(owner.Id, execution?.Job.InitiatedByUserId, "tickets", owner.InvitationEmail!, $"Ваши приглашения — {owner.Event.Name}", "Вы успешно зарегистрированы. Приглашения приложены к письму.", "<p>Вы успешно зарегистрированы. Приглашения приложены к письму.</p>", files, ticketIds, ct);
                await placements.GuestTransaction(ownerId, async () =>
                {
                    foreach (var ticket in pending) recipients[ticket.GuestId].TicketSentAt = DateTimeOffset.UtcNow;
                    Audit(owner, "invitation_tickets_sent", null, owner.Name, "PDF-приглашения переданы SMTP-серверу");
                    await db.SaveChangesAsync();
                    if (execution != null) await execution.Complete();
                    return true;
                });
            }
            else if (execution != null) await execution.Complete();
            return new InvitationResponse(true, true, null, bundle.Select(x => new InvitationTicket(x.Id, x.Name)).ToList());
        }
        catch (Exception ex) when (execution == null && ex is not OperationCanceledException)
        {
            logger.LogWarning("Ticket delivery failed for guest {GuestId}: {ErrorType}", ownerId, ex.GetType().Name);
            db.ChangeTracker.Clear();
            var owner = await db.Guests.SingleAsync(x => x.Id == ownerId);
            return new(true, false, "Регистрация сохранена. Приглашения не удалось отправить по почте. Скачайте их или повторите отправку.", (await Bundle(owner)).Select(x => new InvitationTicket(x.Id, x.Name)).ToList());
        }
    }
    private async Task PrepareTickets(List<Guest> bundle, CancellationToken ct)
    {
        if (bundle.Count == 0) return;
        var style = await DefaultTicket(bundle[0].EventId);
        var background = await db.Images.Where(x => x.Id == style.BackgroundImageId)
            .Select(x => x.Data).SingleOrDefaultAsync(ct)
            ?? throw new InvalidOperationException("Подложка приглашения не найдена.");
        style = style with { BackgroundSha256 = Convert.ToHexString(SHA256.HashData(background)) };
        var snapshot = JsonSerializer.Serialize(style);
        var ids = bundle.Select(x => x.Id).ToArray();
        var current = await db.GuestTickets.Where(x => ids.Contains(x.GuestId) && x.IsCurrent)
            .Select(x => new { x.Id, x.GuestId, x.TemplateSnapshot }).ToDictionaryAsync(x => x.GuestId, ct);
        var replacements = new List<GuestTicket>();
        foreach (var guest in bundle)
        {
            if (current.TryGetValue(guest.Id, out var saved) && saved.TemplateSnapshot == snapshot) continue;
            var data = await renderer.RenderAsync(guest, style, BaseUrl(allowCurrentSite: true), ct, background);
            replacements.Add(new GuestTicket { GuestId = guest.Id, TemplateSnapshot = snapshot,
                Data = data, CreatedAt = DateTimeOffset.UtcNow });
        }
        if (replacements.Count == 0) return;
        // The caller holds the event lock. Retire versions before inserting into the partial unique index.
        var replaced = replacements.Select(x => x.GuestId).ToArray();
        await db.GuestTickets.Where(x => replaced.Contains(x.GuestId) && x.IsCurrent)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsCurrent, false), ct);
        db.GuestTickets.AddRange(replacements);
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<GuestTicket> PendingTickets(Guest owner, List<Guest> bundle)
    {
        var ids = bundle.Select(x => x.Id).ToArray();
        return db.GuestTickets.AsNoTracking().Where(t => ids.Contains(t.GuestId) && t.IsCurrent &&
            !db.GuestMailAttempts.Any(a => a.GuestId == owner.Id && a.MailType == "tickets"
                && a.RecipientEmail == owner.InvitationEmail && a.Status == "accepted"
                && a.Attachments.Any(f => f.TicketId == t.Id)));
    }

    private async Task<bool> AllSent(Guest owner, List<Guest> bundle) =>
        bundle.All(g => g.TicketSentAt.HasValue) && !await PendingTickets(owner, bundle).AnyAsync();

    private async Task<byte[]> Ticket(Guest guest, long? templateId, CancellationToken ct)
    {
        if (!IsApproved(guest) || guest.Status == "rejected") throw new InvalidOperationException("Согласование гостя отозвано.");
        if (templateId.HasValue)
        {
            var item = await db.TicketTemplates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == templateId && x.EventId == guest.EventId, ct)
                ?? throw new InvalidOperationException("Шаблон приглашения не найден.");
            var style = new TicketStyle(item.Id, item.BackgroundImageId, item.QrX, item.QrY, item.QrSize, item.QrRadius);
            return await renderer.RenderAsync(guest, style, BaseUrl(allowCurrentSite: true), ct);
        }
        var current = db.GuestTickets.Where(x => x.GuestId == guest.Id && x.IsCurrent).Select(x => x.Data);
        var saved = await current.SingleOrDefaultAsync(ct);
        if (saved is not null) return saved;
        await PrepareTickets([guest], ct);
        return await current.SingleAsync(ct);
    }
    public async Task<byte[]> GetPublicTicketAsync(string code, long guestId, CancellationToken ct = default)
    {
        var owner = await Resolve(code);
        if (owner.Status != "invitation_accepted") throw new InvalidOperationException("Сначала подтвердите участие.");
        return await placements.GuestTransaction(owner.Id, async () =>
        {
            owner = await Resolve(code);
            var guest = (await Bundle(owner)).SingleOrDefault(x => x.Id == guestId)
                ?? throw new UnauthorizedAccessException("Приглашение недоступно по этой ссылке.");
            return await Ticket(guest, null, ct);
        });
    }
    public async Task<byte[]> GetTicketAsync(long eventId, long guestId, long loginId, long? templateId, CancellationToken ct = default)
    {
        if (!(await permissions.GetUserGroupInEventAsync(loginId, eventId)).HasValue) throw new UnauthorizedAccessException();
        return await placements.GuestTransaction(guestId, async () =>
        {
            var guest = await db.Guests.Include(x => x.ParentGuest).SingleAsync(x => x.Id == guestId);
            if (guest.EventId != eventId || guest.ParentGuest?.Status == "rejected" || guest.ParentGuest?.IsDeleted == true
                || (guest.ParentGuestId.HasValue && guest.ParentGuest is null)) throw new UnauthorizedAccessException();
            return await Ticket(guest, templateId, ct);
        });
    }
}
