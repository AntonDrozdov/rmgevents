using System.Text.RegularExpressions;
using Application.Entities;
using Application.Services;
using Infrastructure.Data;
using Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

var connection = Environment.GetEnvironmentVariable("PASSWORD_SETUP_TEST_POSTGRES")
    ?? throw new InvalidOperationException("Set PASSWORD_SETUP_TEST_POSTGRES to run against a disposable test database.");
var settings = new NpgsqlConnectionStringBuilder(connection) { Database = "password_setup_checks_" + Guid.NewGuid().ToString("N") };
var options = new DbContextOptionsBuilder<ApplicationDbContext>()
    .UseNpgsql(settings.ConnectionString, provider => provider.EnableRetryOnFailure()).Options;
await using var db = new ApplicationDbContext(options);
var sender = new CapturingEmailSender();
var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Smtp:PublicBaseUrl"] = "https://example.test" }).Build();
var hasher = new PasswordHasher<Login>();
PasswordSetupService Service(ApplicationDbContext context) => new(context, sender, config, hasher);
void Check(bool valid, string message) { if (!valid) throw new Exception(message); Console.WriteLine("PASS " + message); }
try
{
    await db.Database.MigrateAsync();
    var login = new Login { LoginValue = "new-employee", PasswordHash = "not-set", MustChangePassword = true, CreatedAt = DateTimeOffset.UtcNow };
    db.Logins.Add(login);
    await db.SaveChangesAsync();
    var service = Service(db);
    Check((await service.IssueAsync(login.Id, "employee@example.test", "initial_setup")).Sent, "initial setup issues a link without contacting a real mail server");
    var token = sender.Token;
    Check((await service.ValidateAsync(token)).Valid, "new link is valid before setting a password");
    Check(await service.CompleteAsync(token, "FirstPassword123"), "first password setup succeeds with Npgsql retry strategy enabled");
    var saved = await db.Logins.AsNoTracking().SingleAsync(item => item.Id == login.Id);
    Check(!saved.MustChangePassword && hasher.VerifyHashedPassword(saved, saved.PasswordHash, "FirstPassword123") != PasswordVerificationResult.Failed, "password and completed setup state persist in the database");
    Check(!(await service.ValidateAsync(token)).Valid && !await service.CompleteAsync(token, "OverwritePassword123"), "used link cannot change the password again");
    await service.IssueAsync(login.Id, "employee@example.test", "reset");
    var superseded = sender.Token;
    await service.IssueAsync(login.Id, "employee@example.test", "reset");
    Check(!(await service.ValidateAsync(superseded)).Valid, "issuing a new link invalidates the previous unused link");
    var concurrentToken = sender.Token;
    await using var first = new ApplicationDbContext(options);
    await using var second = new ApplicationDbContext(options);
    var results = await Task.WhenAll(Service(first).CompleteAsync(concurrentToken, "ConcurrentOne123"), Service(second).CompleteAsync(concurrentToken, "ConcurrentTwo123"));
    Check(results.Count(result => result) == 1, "concurrent submissions consume the link exactly once");
    Check(!(await service.ValidateAsync(concurrentToken)).Valid, "concurrently used link remains invalid");
}
finally { await db.Database.EnsureDeletedAsync(); }

sealed class CapturingEmailSender : IEmailSender
{
    public string Token { get; private set; } = "";
    public void ValidateConfiguration() { }
    public Task SendAsync(string email, string subject, string text, string html, IReadOnlyList<MailFile> files, CancellationToken ct = default)
    {
        Token = Regex.Match(text, "token=([A-F0-9]{64})").Groups[1].Value;
        return Task.CompletedTask;
    }
}
