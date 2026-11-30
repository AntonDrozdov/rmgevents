using Application.Services;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;

namespace Infrastructure.Services;

public sealed class SmtpEmailSender(IConfiguration config) : IEmailSender
{
    private bool connectionUnavailable;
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
        if (connectionUnavailable) throw new InvalidOperationException("SMTP-соединение недоступно. Проверьте настройки и повторите отправку.");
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
        using var smtp = new SmtpClient { Timeout = 30000 };
        var security = Enum.Parse<SecureSocketOptions>(config["Smtp:Security"]!);
        try
        {
            await smtp.ConnectAsync(config["Smtp:Host"]!, int.Parse(config["Smtp:Port"]!), security, ct);
            if (!string.IsNullOrWhiteSpace(config["Smtp:Username"]))
                await smtp.AuthenticateAsync(config["Smtp:Username"]!, config["Smtp:Password"] ?? "", ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Do not repeat a 30-second connection/auth timeout for every guest in this request.
            connectionUnavailable = true;
            throw;
        }
        await smtp.SendAsync(message, ct);
        // A failed QUIT must not report a queued message as an unsuccessful send.
        try { await smtp.DisconnectAsync(true, ct); }
        catch (Exception ex) when (ex is IOException or MailKit.ProtocolException) { }
    }
}
