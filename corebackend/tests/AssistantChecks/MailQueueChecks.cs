using Application.Entities;
using Application.Repositories;
using Application.Services;
using Infrastructure.Data;
using Infrastructure.Repositories;
using Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Text.RegularExpressions;

public static class MailQueueChecks
{
    public static async Task Run(ApplicationDbContext db, Action<bool, string> check)
    {
        db.ChangeTracker.Clear();
        var options = Options.Create(new MailQueueOptions());
        var queue = new MailQueue(db, options);
        var smtp = new InvitationChecks.RecordingMail();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Smtp:PublicBaseUrl"] = "https://events.test" }).Build();
        var permissions = Stub<IPermissionService>.Create((method, _) => method.Name switch
        {
            "GetUserGroupInEventAsync" => Task.FromResult<long?>(2),
            _ => Task.FromResult(true)
        });
        var guard = new EventStateGuard(new EventRepository(db));
        var service = new InvitationService(db, new PlacementService(db, permissions, guard),
            new GuestRepository(db), permissions, guard, smtp, new TicketRenderer(db), config,
            NullLogger<InvitationService>.Instance, queue: queue);
        var passwords = new PasswordSetupService(db, smtp, config, new PasswordHasher<Login>(), queue);
        Guest Person(string name, string? email) => new() { Name = name, Email = email, EventId = 1,
            GroupId = 2, CreatedByUserId = 1, Status = "approved", ManagerApproved = true };
        var owner = Person("Queue owner", "queue@example.test");
        var child = Person("Queue companion", null); child.ParentGuest = owner;
        var missing = Person("No address", null);
        db.AddRange(owner, child, missing);
        await db.SaveChangesAsync();
        GuestSelection Selection(params long[] ids) => new(false, ids, [], null, [], false, [], [], [], [], false);
        var batch = await service.SendAsync(1, 1, Selection(owner.Id, child.Id, missing.Id), bulk: true);
        check(batch.SentCount == 1 && batch.CompanionCount == 1 && batch.Skipped.Single().Reason == "missing_email"
            && owner.Status == "approved" && child.Status == "approved" && smtp.Messages.Count == 0,
            "enqueue validates individual recipients without SMTP or premature guest transitions");
        check((await service.SendAsync(1, 1, Selection(owner.Id))).Skipped.Single().Reason == "already_queued",
            "interactive and bulk share active job uniqueness");
        async Task<MailExecution> Claim(string lane)
        {
            db.ChangeTracker.Clear();
            var job = (await queue.Claim(lane, Guid.NewGuid(), default)).Single();
            db.Attach(job);
            return new MailExecution(db, job, smtp, options.Value);
        }
        var letter = await Claim("bulk");
        await service.ExecuteGuestJob(letter, default);
        check(letter.Job.Status == "completed" && smtp.Messages.Count == 1 &&
            await db.Guests.CountAsync(x => (x.Id == owner.Id || x.Id == child.Id) && x.Status == "invited") == 2,
            "accepted SMTP delivers a family invitation and completes the queue job");
        var code = Regex.Match(smtp.Messages.Single().Text, "/approve/([0-9A-F]{64})").Groups[1].Value;
        var registration = await service.AcceptAsync(code, "Queue owner", true);
        check(registration.JobId.HasValue && smtp.Messages.Count == 1 && registration.Tickets.Count == 2,
            "registration commits both PDFs and queues a single interactive job");
        var tickets = await Claim("interactive");
        await service.ExecuteGuestJob(tickets, default);
        check(smtp.Messages.Last().Files.Count == 2 && tickets.Job.Status == "completed", "worker sends committed PDF versions");
        await db.Logins.Where(l => l.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(l => l.AccountEmail, "test@example.test"));
        var setup = await passwords.IssueAsync(1, "test@example.test", "password_reset", 1, eventId: 1);
        var reset = await Claim("interactive");
        await passwords.ExecutePasswordJob(reset, default);
        check(reset.Job.Id == setup.JobId && await db.PasswordMailAttempts.AnyAsync(x => x.MailQueueId == setup.JobId && x.Status == "accepted")
            && (await passwords.ValidateAsync(Regex.Match(smtp.Messages.Last().Text, "token=([A-F0-9]{64})").Groups[1].Value)).Valid,
            "password job generates a usable link and a separate attempt");
        MailJob Job(string key, string lane) => new() { EventGuestId = owner.Id, EventId = 1, QueueType = lane,
            IdempotencyKey = key, MailType = "invitation", RecipientEmail = "queue@example.test" };
        foreach (var lane in new[] { "interactive", "bulk" })
        {
            await queue.Enqueue(Job(lane, lane), default);
            var execution = await Claim(lane);
            smtp.FailLetters = true;
            try { await execution.Send("queue@example.test", "test", "", "", [], [], default); }
            catch (InvalidOperationException) { await execution.Fail(new MailConnectionException(new IOException(), true)); }
            check(execution.Job.Status == (lane == "bulk" ? "retry" : "failed"), "temporary error policy " + lane);
        }
        await queue.Enqueue(Job("interrupted", "interactive"), default);
        var interrupted = await Claim("interactive");
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE corebackend.mail_queue SET lease_until=now()-interval '1 minute' WHERE status='processing';
            INSERT INTO corebackend.event_guest_mail_attempts (event_guest_id,mail_queue_id,mail_type,recipient_email,started_at,status)
            SELECT event_guest_id,id,mail_type,recipient_email,now(),'sending' FROM corebackend.mail_queue WHERE status='processing';
            UPDATE corebackend.mail_queue SET expires_at=now()-interval '1 day' WHERE status='retry';
            """);
        await queue.Recover(default);
        check(await db.MailJobs.AnyAsync(j => j.Id == interrupted.Job.Id && j.Status == "unknown")
            && await db.MailJobs.AnyAsync(j => j.IdempotencyKey == "bulk" && j.Status == "cancelled"),
            "restart never replays interrupted or expired mail");
        await db.Database.ExecuteSqlRawAsync("UPDATE corebackend.mail_queue SET completed_at=now()-interval '1 day' WHERE completed_at IS NOT NULL");
        await queue.Cleanup(default);
        check(!await db.MailJobs.AnyAsync() && await db.PasswordMailAttempts.AnyAsync(a => a.MailQueueId == null)
            && await db.GuestMailAttempts.AnyAsync(a => a.GuestId == owner.Id && a.MailQueueId == null && a.Attachments.Count == 2),
            "daily cleanup preserves both journals and ticket attachments");
        for (var i = 0; i < 105; i++) await queue.Enqueue(Job("load" + i, "bulk"), default);
        await using var other = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(db.Database.GetConnectionString()).Options);
        var parallel = await Task.WhenAll(queue.Claim("bulk", Guid.NewGuid(), default),
            new MailQueue(other, options).Claim("bulk", Guid.NewGuid(), default));
        check(parallel.All(x => x.Count == 50) && parallel.SelectMany(x => x).Select(j => j.Id).Distinct().Count() == 100
            && (await queue.Claim("bulk", Guid.NewGuid(), default)).Count == 5,
            "concurrent workers claim distinct batches of 50, 50 and 5");
        db.ChangeTracker.Clear();
    }
}
