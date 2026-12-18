using Application.Entities;
using Application.Services;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Services;

/// <summary>Durable SMTP attempts use a separate connection, never the participation transaction.</summary>
public sealed class GuestMailDelivery(ApplicationDbContext db, IEmailSender sender, MailExecution? execution = null)
{
    private ApplicationDbContext Journal() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseNpgsql(db.Database.GetConnectionString(), x => x.EnableRetryOnFailure()).Options);

    public async Task SendAsync(long guestId, long? userId, string type, string recipient, string subject,
        string text, string html, IReadOnlyList<MailFile> files, IReadOnlyList<long> ticketIds, CancellationToken ct)
    {
        if (execution != null)
        {
            await execution.Send(recipient, subject, text, html, files, ticketIds, ct);
            return;
        }
        await using var journal = Journal();
        var previous = await journal.GuestMailAttempts.Where(x => x.GuestId == guestId && x.MailType == type)
            .OrderByDescending(x => x.Id).Select(x => (long?)x.Id).FirstOrDefaultAsync(ct);
        var attempt = new GuestMailAttempt { GuestId = guestId, InitiatedByUserId = userId, MailType = type,
            RecipientEmail = recipient, Status = "sending", RetryOfId = previous,
            Attachments = ticketIds.Select(id => new GuestMailAttachment { TicketId = id }).ToList() };
        // Direct callers have no queue lease. Reserve the exact attachments before leaving the database.
        var reserved = await journal.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var tx = await journal.Database.BeginTransactionAsync(ct);
            await journal.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({-guestId})", ct);
            if (ticketIds.Count > 0 && await journal.GuestMailAttempts.AnyAsync(a =>
                a.GuestId == guestId && a.RecipientEmail == recipient && (a.Status == "accepted" ||
                (a.Status == "sending" && a.StartedAt > DateTimeOffset.UtcNow.AddMinutes(-2))) &&
                a.Attachments.Any(f => ticketIds.Contains(f.TicketId)), ct)) return false;
            journal.Add(attempt);
            await journal.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return true;
        });
        if (!reserved) return;
        try
        {
            await sender.SendAsync(recipient, subject, text, html, files, ct);
        }
        catch (Exception ex)
        {
            var definiteFailure = ex is InvalidOperationException or MailKit.Net.Smtp.SmtpCommandException or MailKit.Security.AuthenticationException;
            attempt.Status = definiteFailure ? "error" : "unknown";
            attempt.ErrorCode = ex.GetType().Name;
            attempt.ErrorMessage = definiteFailure ? "SMTP-отправка завершилась ошибкой. Проверьте настройки и адрес получателя." : "Результат отправки не подтверждён. Письмо могло быть принято сервером.";
            attempt.CompletedAt = DateTimeOffset.UtcNow;
            await journal.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        attempt.Status = "accepted"; attempt.CompletedAt = DateTimeOffset.UtcNow;
        await journal.SaveChangesAsync(CancellationToken.None);
    }
}
