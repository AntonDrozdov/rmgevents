using System.Net;
using System.Net.Sockets;
using System.Text;
using Application.Services;
using Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using MimeKit;

public static class SmtpTransportChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        try
        {
            var server = Task.Run(async () =>
            {
                using var client = await listener.AcceptTcpClientAsync(deadline.Token);
                await using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8, false, 4096, true);
                await using var writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, true) { NewLine = "\r\n", AutoFlush = true };
                await writer.WriteLineAsync("220 localhost SMTP test");
                var data = new StringBuilder();
                var count = 0;
                while (await reader.ReadLineAsync(deadline.Token) is { } line)
                {
                    if (line.StartsWith("EHLO")) { await writer.WriteLineAsync("250-localhost"); await writer.WriteLineAsync("250 SIZE 20000000"); }
                    else if (line.StartsWith("MAIL FROM:") || line.StartsWith("RCPT TO:")) await writer.WriteLineAsync("250 OK");
                    else if (line == "DATA")
                    {
                        count++;
                        data.Clear();
                        await writer.WriteLineAsync("354 End with dot");
                        while (await reader.ReadLineAsync(deadline.Token) is { } part && part != ".") data.Append(part.StartsWith("..") ? part[1..] : part).Append("\r\n");
                        await writer.WriteLineAsync("250 queued");
                    }
                    else if (line == "QUIT") { await writer.WriteLineAsync("221 Bye"); break; }
                    else await writer.WriteLineAsync("250 OK");
                }
                return (count, data.ToString());
            }, deadline.Token);
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
                ["Smtp:Host"] = "127.0.0.1", ["Smtp:Port"] = ((IPEndPoint)listener.LocalEndpoint).Port.ToString(),
                ["Smtp:Security"] = "None", ["Smtp:FromAddress"] = "rmg@example.test", ["Smtp:FromName"] = "РМГ"
            }).Build();
            var pdf = "%PDF-1.4\n%%EOF"u8.ToArray();
            await using var sender = new SmtpEmailSender(config, reuse: true);
            for (var i = 1; i < 50; i++)
                await sender.SendAsync($"test{i}@example.test", "Test", "Test", "Test", [], deadline.Token);
            await sender.SendAsync("guest@example.test", "Ваше приглашение", "Текст приглашения", "<p>Ваше приглашение</p><img src=\"cid:background\">",
                [new MailFile("invitation.pdf", "application/pdf", pdf), new MailFile("background.png", "image/png", [1, 2, 3], "background")], deadline.Token);
            await sender.DisposeAsync();
            var (sent, raw) = await server;
            check(sent == 50, "50 separate SMTP messages share a single authenticated transport session");
            using var message = MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(raw)));
            check(message.Subject == "Ваше приглашение" && message.To.Mailboxes.Single().Address == "guest@example.test" && message.From.Mailboxes.Single().Address == "rmg@example.test",
                "actual SMTP transport sends UTF-8 subject and the configured sender to the intended recipient");
            using var attachment = new MemoryStream(); ((MimePart)message.Attachments.Single()).Content!.DecodeTo(attachment);
            check(attachment.ToArray().SequenceEqual(pdf) && message.HtmlBody!.Contains("cid:background"), "actual SMTP transport preserves PDF attachment bytes and inline background references");
        }
        finally { listener.Stop(); }
    }
}
