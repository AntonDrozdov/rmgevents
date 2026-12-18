using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Application.Entities;
using Application.Services;
using Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Infrastructure.Services;

public sealed class PasswordSetupService(
    ApplicationDbContext db,
    IEmailSender emailSender,
    IConfiguration configuration,
    IPasswordHasher<Login> passwordHasher, MailQueue? queue = null) : IPasswordSetupService
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(24);

    public async Task<PasswordSetupDelivery> IssueAsync(
        long loginId,
        string recipientEmail,
        string purpose,
        long? initiatedByLoginId = null,
        CancellationToken cancellationToken = default, long? eventId = null)
    {
        recipientEmail = recipientEmail.Trim();
        if (!InvitationService.ValidEmail(recipientEmail))
            throw new InvalidOperationException("Для отправки ссылки укажите корректный email учётной записи.");

        var login = await db.Logins.SingleOrDefaultAsync(x => x.Id == loginId, cancellationToken)
            ?? throw new InvalidOperationException("Учётная запись сотрудника не найдена.");

        if (queue != null)
        {
            return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
                var queued = await queue.Enqueue(new MailJob {
                    MailType = purpose == "initial_setup" ? "password_setup" : "password_reset",
                    EventId = eventId, InitiatedByLoginId = initiatedByLoginId, RecipientEmail = recipientEmail,
                    IdempotencyKey = $"password:{loginId}"
                }, cancellationToken);
                if (!queued.Added) return new PasswordSetupDelivery(false, recipientEmail, "Письмо уже в очереди.");
                var token = await CreateToken(loginId, recipientEmail, purpose, initiatedByLoginId, cancellationToken);
                await db.MailJobs.Where(j => j.Id == queued.Id).ExecuteUpdateAsync(
                    s => s.SetProperty(j => j.PasswordTokenId, token.Id), cancellationToken);
                await tx.CommitAsync(cancellationToken);
                return new PasswordSetupDelivery(false, recipientEmail, JobId: queued.Id);
            });
        }
        var setupToken = await CreateToken(loginId, recipientEmail, purpose, initiatedByLoginId, cancellationToken);
        return await Deliver(login, setupToken, null, cancellationToken);
    }

    private async Task<PasswordSetupToken> CreateToken(long loginId, string recipientEmail, string purpose,
        long? initiatedByLoginId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        await db.PasswordSetupTokens
            .Where(x => x.LoginId == loginId && x.UsedAt == null && x.InvalidatedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.InvalidatedAt, now), cancellationToken);

        var rawToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var setupToken = new PasswordSetupToken
        {
            LoginId = loginId,
            TokenHash = HashToken(rawToken),
            Purpose = purpose,
            RecipientEmail = recipientEmail,
            CreatedAt = now,
            ExpiresAt = now.Add(TokenLifetime),
            InitiatedByLoginId = initiatedByLoginId
        };
        db.PasswordSetupTokens.Add(setupToken);
        await db.SaveChangesAsync(cancellationToken);

        return setupToken;
    }

    internal async Task ExecutePasswordJob(MailExecution execution, CancellationToken ct)
    {
        var job = execution.Job;
        var token = await db.PasswordSetupTokens.Include(x => x.Login)
            .SingleOrDefaultAsync(x => x.Id == job.PasswordTokenId && x.InvalidatedAt == null &&
                x.UsedAt == null && x.ExpiresAt > DateTimeOffset.UtcNow, ct);
        if (token == null || token.RecipientEmail != job.RecipientEmail ||
            !string.Equals(token.Login.AccountEmail?.Trim(), job.RecipientEmail, StringComparison.OrdinalIgnoreCase) ||
            job.EventId.HasValue && !await db.Users.AnyAsync(u => u.EventId == job.EventId && u.LoginId == token.LoginId && !u.Event!.IsArchived, ct))
            throw new InvalidOperationException("Ссылка больше не актуальна.");
        await Deliver(token.Login, token, execution, ct);
    }

    private async Task<PasswordSetupDelivery> Deliver(Login login, PasswordSetupToken setupToken, MailExecution? execution, CancellationToken cancellationToken)
    {
        var purpose = setupToken.Purpose;
        var recipientEmail = setupToken.RecipientEmail;
        var rawToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        setupToken.TokenHash = HashToken(rawToken);
        try
        {
            emailSender.ValidateConfiguration();
            var baseUrl = PublicBaseUrl();
            var url = $"{baseUrl}/set-password?token={rawToken}";
            var subject = purpose == "initial_setup"
                ? "Установка пароля RMG Events"
                : "Смена пароля RMG Events";
            var heading = purpose == "initial_setup"
                ? "Для вашей учётной записи создан доступ к RMG Events."
                : "Для вашей учётной записи запрошена смена пароля.";
            var text = $"{heading}\nЛогин: {login.LoginValue}\nСсылка действует 24 часа: {url}\nЕсли вы не ожидали это письмо, не переходите по ссылке.";
            var html = $"<html><body><div style=\"max-width:640px;margin:auto;padding:32px;font-family:Arial,sans-serif\"><h2>{WebUtility.HtmlEncode(subject)}</h2><p>{WebUtility.HtmlEncode(heading)}</p><p>Логин: <strong>{WebUtility.HtmlEncode(login.LoginValue)}</strong></p><p><a style=\"display:inline-block;padding:12px 20px;background:#292962;color:white;text-decoration:none;border-radius:6px\" href=\"{WebUtility.HtmlEncode(url)}\">Установить пароль</a></p><p>Ссылка действует 24 часа. Если вы не ожидали это письмо, просто проигнорируйте его.</p></div></body></html>";

            if (execution != null)
                await execution.Send(recipientEmail, subject, text, html, [], [], cancellationToken, login.Id);
            else await emailSender.SendAsync(recipientEmail, subject, text, html, [], cancellationToken);
            setupToken.EmailSentAt = DateTimeOffset.UtcNow;
            setupToken.SendError = null;
            if (execution != null) await execution.Complete();
            else await db.SaveChangesAsync(CancellationToken.None);
            return new PasswordSetupDelivery(true, recipientEmail);
        }
        catch (Exception exception) when (execution == null && exception is not OperationCanceledException)
        {
            setupToken.SendError = "Письмо не отправлено. Проверьте SMTP и адрес получателя.";
            await db.SaveChangesAsync(CancellationToken.None);
            return new PasswordSetupDelivery(false, recipientEmail, setupToken.SendError);
        }
    }

    public async Task<PasswordSetupValidation> ValidateAsync(string token, CancellationToken cancellationToken = default)
    {
        if (!ValidToken(token)) return new(false);
        var hash = HashToken(token);
        var login = await db.PasswordSetupTokens
            .AsNoTracking()
            .Where(x => x.TokenHash == hash && x.UsedAt == null && x.InvalidatedAt == null && x.ExpiresAt > DateTimeOffset.UtcNow)
            .Select(x => x.Login.LoginValue)
            .SingleOrDefaultAsync(cancellationToken);
        return login is null ? new(false) : new(true, login);
    }

    public async Task<bool> CompleteAsync(string token, string newPassword, CancellationToken cancellationToken = default)
    {
        if (!ValidToken(token)) return false;
        var hash = HashToken(token);
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            var now = DateTimeOffset.UtcNow;
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var setupToken = await db.PasswordSetupTokens.AsNoTracking()
                .Include(x => x.Login)
                .SingleOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);
            if (setupToken is null || setupToken.UsedAt.HasValue || setupToken.InvalidatedAt.HasValue || setupToken.ExpiresAt <= now)
                return false;

            var claimed = await db.PasswordSetupTokens
                .Where(x => x.Id == setupToken.Id && x.UsedAt == null && x.InvalidatedAt == null && x.ExpiresAt > now)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.UsedAt, now), cancellationToken);
            if (claimed != 1) return false;

            var passwordHash = passwordHasher.HashPassword(setupToken.Login, newPassword);
            await db.Logins.Where(x => x.Id == setupToken.LoginId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.PasswordHash, passwordHash)
                    .SetProperty(x => x.MustChangePassword, false), cancellationToken);
            await db.PasswordSetupTokens
                .Where(x => x.LoginId == setupToken.LoginId && x.Id != setupToken.Id && x.UsedAt == null && x.InvalidatedAt == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.InvalidatedAt, now), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        });
    }

    private string PublicBaseUrl()
    {
        var value = configuration["Smtp:PublicBaseUrl"]?.TrimEnd('/');
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || !string.IsNullOrEmpty(uri.UserInfo))
            throw new InvalidOperationException("Укажите публичный адрес приложения в Smtp__PublicBaseUrl.");
        return value!;
    }

    private static bool ValidToken(string? token) => Regex.IsMatch(token ?? "", "\\A[0-9A-Fa-f]{64}\\z");
    private static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
