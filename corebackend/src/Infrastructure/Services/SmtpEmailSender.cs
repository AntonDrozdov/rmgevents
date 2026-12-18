using Application.Services;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;

namespace Infrastructure.Services;

public sealed class MailConnectionException(Exception inner, bool temporary)
    : Exception("SMTP connection failed", inner)
{
    public bool Temporary => temporary;
}

public sealed class SmtpEmailSender(IConfiguration config, bool reuse = false) : IEmailSender, IAsyncDisposable
{
    private SmtpClient? client;
    public async ValueTask DisposeAsync()
    {
        if (client == null) return;
        try { if (client.IsConnected) await client.DisconnectAsync(true); }
        catch (Exception ex) when (ex is IOException or MailKit.ProtocolException or OperationCanceledException) { }
        finally { client.Dispose(); client = null; }
    }
    public void ValidateConfiguration()
    {
        if (string.IsNullOrWhiteSpace(config["Smtp:Host"]) || !InvitationService.ValidEmail(config["Smtp:FromAddress"])
            || !int.TryParse(config["Smtp:Port"], out var port) || port is < 1 or > 65535
            || config["Smtp:Security"] is not ("StartTls" or "SslOnConnect" or "None"))
            throw new InvalidOperationException("SMTP не настроен. Заполните deploy/.env.smtp и пересоздайте backend.");
    }
    public async Task SendAsync(string email, string subject, string text, string html, IReadOnlyList<MailFile> files, CancellationToken ct = default)
    {
        ValidateConfiguration();
        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress(config["Smtp:FromName"] ?? "RMG", config["Smtp:FromAddress"]!));
        message.To.Add(MailboxAddress.Parse(email));
        message.Subject = subject;
        var body = new BodyBuilder { TextBody = text, HtmlBody = html };
        foreach (var file in files)
        {
            var part = file.ContentId is null
                ? body.Attachments.Add(file.Name, file.Data, ContentType.Parse(file.ContentType))
                : body.LinkedResources.Add(file.Name, file.Data, ContentType.Parse(file.ContentType));
            if (file.ContentId is not null) part.ContentId = file.ContentId;
        }
        message.Body = body.ToMessageBody();
        var smtp = client ??= new SmtpClient { Timeout = 30000 };
        var security = Enum.Parse<SecureSocketOptions>(config["Smtp:Security"]!);
        try
        {
            if (smtp.IsConnected)
            {
                try { await smtp.NoOpAsync(ct); }
                catch (Exception ex) when (ex is IOException or MailKit.ProtocolException)
                {
                    smtp.Dispose();
                    smtp = client = new SmtpClient { Timeout = 30000 };
                }
            }
            if (!smtp.IsConnected)
            {
                await smtp.ConnectAsync(config["Smtp:Host"]!, int.Parse(config["Smtp:Port"]!), security, ct);
                if (!string.IsNullOrWhiteSpace(config["Smtp:Username"]))
                    await smtp.AuthenticateAsync(config["Smtp:Username"]!, config["Smtp:Password"] ?? "", ct);
            }
        }
        catch (Exception ex)
        {
            smtp.Dispose(); client = null;
            throw new MailConnectionException(ex, ex is not AuthenticationException &&
                (ex is not SmtpCommandException command || (int)command.StatusCode < 500));
        }
        try { await smtp.SendAsync(message, ct); }
        catch { smtp.Dispose(); client = null; throw; }
        finally { if (!reuse) await DisposeAsync(); }
    }
}
