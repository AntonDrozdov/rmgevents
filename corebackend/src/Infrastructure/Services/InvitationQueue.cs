using Application.Entities;
using Application.Services;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Services;

public sealed partial class InvitationService
{
    private static string SkipReason(Guest g, string message) => message switch
    {
        "Гость вне доступной группы" => "access_denied",
        "Некорректный email" => "invalid_email",
        "Для основного гостя обязателен email" => "missing_email",
        "Выделите также основного гостя с email" => "parent_not_selected",
        "Основной гость должен быть согласован и иметь email" or "Согласование основного гостя отозвано" => "parent_not_approved",
        _ when g.IsDeleted => "guest_deleted",
        _ when g.Status == "invitation_accepted" => "already_accepted",
        _ when !IsApproved(g) => "not_approved",
        _ => "invalid_status"
    };

    private async Task<InvitationSendResult> QueueInvitations(List<Guest> selected, User actor, bool bulk, CancellationToken ct)
    {
        var ids = selected.Select(x => x.Id).ToHashSet();
        var result = new InvitationSendResult(0, 0, []) { Total = selected.Count };
        var valid = new List<Guest>();
        void Skip(Guest guest, string reason, string message)
        {
            var name = reason == "access_denied" ? "" : guest.Name;
            result.Skipped.Add(new(guest.Id, name, reason, message));
            result.Errors.Add($"{name}: {message}");
        }
        foreach (var guest in selected)
        {
            var error = await Error(guest, actor.LoginId, ids);
            if (error == null) valid.Add(guest);
            else
            {
                var reason = SkipReason(guest, error);
                Skip(guest, reason, reason switch
                {
                    "guest_deleted" => "Гость удалён.",
                    "already_accepted" => "Гость уже принял приглашение.",
                    "not_approved" => "Гость не согласован.",
                    _ => error
                });
            }
        }

        var attached = 0;
        var children = valid.Where(x => string.IsNullOrWhiteSpace(x.Email)).ToLookup(x => x.ParentGuestId!.Value);
        foreach (var guest in valid.Where(x => !string.IsNullOrWhiteSpace(x.Email)))
        {
            var family = children[guest.Id].ToArray();
            var job = new MailJob {
                QueueType = bulk ? "bulk" : "interactive", MailType = "invitation", EventId = guest.EventId,
                EventGuestId = guest.Id, RecipientEmail = guest.Email!.Trim(), InitiatedByUserId = actor.Id,
                InitiatedByLoginId = actor.LoginId, IdempotencyKey = $"invitation:{guest.Id}",
                CompanionIds = family.Select(x => x.Id).ToArray()
            };
            var queued = await queue!.Enqueue(job, ct);
            if (!queued.Added)
            {
                Skip(guest, "already_queued", "Приглашение уже находится в очереди.");
                foreach (var child in family) Skip(child, "already_queued", "Основной гость уже в очереди.");
                continue;
            }
            result.JobIds.Add(queued.Id);
            attached += family.Length;
        }

        // A companion may be selected separately when the owner already has a valid invitation.
        foreach (var group in children.Where(g => !ids.Contains(g.Key)))
        {
            foreach (var child in group)
            {
                try
                {
                    await AttachCompanion(child.Id, actor, ids, ct);
                    attached++;
                }
                catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
                {
                    Skip(child, "invalid_status", ex.Message);
                }
            }
            var owner = await db.Guests.SingleAsync(x => x.Id == group.Key, ct);
            if (owner.Status == "invitation_accepted" && group.Any(c => !result.Skipped.Any(s => s.GuestId == c.Id)))
            {
                var response = await QueueTickets(owner, ct, actor);
                if (response.JobId is long id) result.JobIds.Add(id);
            }
        }
        foreach (var group in children.Where(g => ids.Contains(g.Key) && valid.All(v => v.Id != g.Key)))
            foreach (var child in group) Skip(child, "parent_not_selected", "Основной гость пропущен.");
        return result with { SentCount = result.JobIds.Count, CompanionCount = attached };
    }

    private async Task<InvitationResponse> QueueTickets(Guest owner, CancellationToken ct, User? actor = null)
    {
        var bundle = await Bundle(owner);
        var job = new MailJob { MailType = "tickets", EventId = owner.EventId, EventGuestId = owner.Id,
            InitiatedByUserId = actor?.Id, InitiatedByLoginId = actor?.LoginId,
            RecipientEmail = owner.InvitationEmail!, IdempotencyKey = $"tickets:{owner.Id}",
            InvitationHash = owner.InvitationTokenHash };
        var queued = await queue!.Enqueue(job, ct);
        return new(true, false, null, bundle.Select(g => new InvitationTicket(g.Id, g.Name)).ToList(),
            queued.Id == 0 ? null : queued.Id);
    }

    internal async Task ExecuteGuestJob(MailExecution execution, CancellationToken ct)
    {
        var job = execution.Job;
        var owner = await db.Guests.SingleOrDefaultAsync(g => g.Id == job.EventGuestId && g.EventId == job.EventId, ct);
        if (owner == null || !string.Equals(owner.Email?.Trim(), job.RecipientEmail, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Гость удалён или email изменён.");
        if (job.InitiatedByLoginId is long login)
        {
            await CheckAccess(owner.EventId, login);
            if (!await db.Users.AnyAsync(x => x.Id == job.InitiatedByUserId && x.EventId == owner.EventId && x.LoginId == login, ct))
                throw new UnauthorizedAccessException();
        }
        if (job.MailType == "tickets")
        {
            if (owner.InvitationTokenHash != job.InvitationHash || owner.InvitationTokenHash == null)
                throw new InvalidOperationException("Приглашение отозвано.");
            await DeliverTickets(owner.Id, ct, manual: job.InitiatedByUserId == null, execution: execution);
            return;
        }
        var selection = new Application.Repositories.GuestSelection(false, [owner.Id, ..job.CompanionIds],
            [], null, [], false, [], [], [], [], false);
        await SendCore(owner.EventId, job.InitiatedByLoginId!.Value, selection, ct, false, execution);
    }
}
