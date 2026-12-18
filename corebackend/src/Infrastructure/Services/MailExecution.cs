using Application.Entities;
using Application.Services;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using MailKit.Net.Smtp;

namespace Infrastructure.Services;

// One scope per claimed job. No network operation runs inside a database transaction.
public sealed class MailExecution(ApplicationDbContext db, MailJob job, IEmailSender sender, MailQueueOptions settings)
{
    public MailJob Job => job;
    private GuestMailAttempt? guest;
    private PasswordMailAttempt? password;
    private bool submitted;
    private bool accepted;
    public bool ConnectionFailed { get; private set; }

    public async Task Send(string address, string subject, string text, string html, IReadOnlyList<MailFile> files,
        IReadOnlyList<long> ticketIds, CancellationToken ct, long? login = null)
    {
        if (db.Database.CurrentTransaction != null || submitted || address != job.RecipientEmail)
            throw new InvalidOperationException("Параметры отправки изменились.");
        if (job.EventGuestId is long guestId)
        {
            var previous = await db.GuestMailAttempts.Where(x => x.GuestId == guestId && x.MailType == job.MailType)
                .OrderByDescending(x => x.Id).Select(x => (long?)x.Id).FirstOrDefaultAsync(ct);
            guest = new GuestMailAttempt { GuestId = guestId, InitiatedByUserId = job.InitiatedByUserId,
                MailQueueId = job.Id, MailType = job.MailType, RecipientEmail = address, Status = "sending",
                RetryOfId = previous, Attachments = ticketIds.Select(id => new GuestMailAttachment { TicketId = id }).ToList() };
            db.Add(guest);
        }
        else
        {
            password = new PasswordMailAttempt { MailQueueId = job.Id, LoginId = login!.Value,
                InitiatedByLoginId = job.InitiatedByLoginId, MailType = job.MailType,
                RecipientEmail = address, StartedAt = DateTimeOffset.UtcNow };
            db.Add(password);
        }
        job.AttemptCount++;
        job.LeaseUntil = DateTimeOffset.UtcNow.AddSeconds(settings.LeaseSeconds);
        await db.SaveChangesAsync(ct);
        var remaining = job.ExpiresAt - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero) throw new InvalidOperationException("Истёк срок отправки.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Min(remaining.TotalSeconds, settings.LeaseSeconds * .75)));
        submitted = true;
        await sender.SendAsync(address, subject, text, html, files, timeout.Token);
        accepted = true;
    }

    private void Result(string status, string? error = null, string? code = null)
    {
        var now = DateTimeOffset.UtcNow;
        if (guest != null)
        {
            guest.Status = status; guest.CompletedAt = now; guest.ErrorCode = code; guest.ErrorMessage = error;
        }
        if (password != null)
        {
            password.Status = status; password.CompletedAt = now; password.ErrorCode = code; password.ErrorMessage = error;
        }
    }

    private void Finish(string status, string? error)
    {
        job.Status = status;
        job.LastError = error;
        job.LockedBy = null;
        job.LeaseUntil = null;
        job.CompletedAt = status == "retry" ? null : DateTimeOffset.UtcNow;
    }

    public Task Complete()
    {
        if (accepted) Result("accepted");
        Finish("completed", null);
        return db.SaveChangesAsync(CancellationToken.None);
    }

    public async Task Fail(Exception ex)
    {
        // Discard any changes from a rolled-back business transaction before updating the journal.
        db.ChangeTracker.Clear();
        var current = await db.MailJobs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == job.Id);
        if (current?.Status != "processing" || current.LockedBy != job.LockedBy) return;
        db.Attach(job);
        job.AttemptCount = current.AttemptCount;
        guest = await db.GuestMailAttempts.SingleOrDefaultAsync(x => x.MailQueueId == job.Id && x.Status == "sending");
        password = await db.PasswordMailAttempts.SingleOrDefaultAsync(x => x.MailQueueId == job.Id && x.Status == "sending");
        ConnectionFailed = ex is MailConnectionException;
        var smtpCode = ex is SmtpCommandException smtp ? (int)smtp.StatusCode : 0;
        var temporary = ex is MailConnectionException { Temporary: true } || smtpCode is >= 400 and < 500;
        var unknown = accepted || submitted && !ConnectionFailed && smtpCode == 0 && ex is not InvalidOperationException;
        var cancelled = !submitted && !ConnectionFailed && ex is InvalidOperationException or UnauthorizedAccessException;
        var status = unknown ? "unknown" : cancelled ? "cancelled" : "failed";
        var message = unknown ? "Результат неизвестен. Письмо могло быть отправлено."
            : ConnectionFailed ? "Почтовый сервер недоступен. Повторите отправку позже."
            : job.ExpiresAt <= DateTimeOffset.UtcNow ? "Истёк срок отправки."
            : ex is UnauthorizedAccessException ? "Доступ к отправке отозван."
            : cancelled ? "Отправка отменена. Проверьте актуальность данных."
            : "Письмо не отправлено. Проверьте адрес и настройки почты.";
        if (submitted && !unknown && temporary && job.QueueType == "bulk" && job.AttemptCount < job.MaxAttempts
            && job.AttemptCount > 0 && job.AttemptCount <= settings.RetryMinutes.Length)
        {
            job.AvailableAt = DateTimeOffset.UtcNow.AddMinutes(settings.RetryMinutes[job.AttemptCount - 1]);
            if (job.AvailableAt < job.ExpiresAt) status = "retry";
        }
        Result(unknown ? "unknown" : "error", message, smtpCode == 0 ? ex.GetType().Name : $"SMTP_{smtpCode}");
        Finish(status, message);
        if (job.PasswordTokenId.HasValue && !unknown)
        {
            var token = await db.PasswordSetupTokens.SingleOrDefaultAsync(x => x.Id == job.PasswordTokenId);
            if (token != null) { token.SendError = message; token.InvalidatedAt ??= DateTimeOffset.UtcNow; }
        }
        await db.SaveChangesAsync();
    }
}
