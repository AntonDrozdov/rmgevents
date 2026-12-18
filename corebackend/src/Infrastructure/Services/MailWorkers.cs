using Application.Services;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Infrastructure.Services;

public sealed class MailAvailability
{
    private long until;
    private int failures;
    public bool Paused => Interlocked.Read(ref until) > DateTime.UtcNow.Ticks;
    public void Observe(bool failed, int seconds)
    {
        if (!failed) Interlocked.Exchange(ref failures, 0);
        else if (Interlocked.Increment(ref failures) >= 3)
            Interlocked.Exchange(ref until, DateTime.UtcNow.AddSeconds(seconds).Ticks);
    }
}

public sealed class InteractiveMailWorker(IServiceScopeFactory scopes, IConfiguration config,
    IOptions<MailQueueOptions> options, MailAvailability availability, ILogger<InteractiveMailWorker> log)
    : MailWorker("interactive", scopes, config, options.Value, availability, log);

public sealed class BulkMailWorker(IServiceScopeFactory scopes, IConfiguration config,
    IOptions<MailQueueOptions> options, MailAvailability availability, ILogger<BulkMailWorker> log)
    : MailWorker("bulk", scopes, config, options.Value, availability, log);

public abstract class MailWorker(string lane, IServiceScopeFactory scopes, IConfiguration config,
    MailQueueOptions settings, MailAvailability availability, ILogger log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var bulk = lane == "bulk";
        await using var sender = new SmtpEmailSender(config, reuse: true);
        var maintenance = DateTimeOffset.MinValue;
        DateOnly? cleaned = null;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var queue = scope.ServiceProvider.GetRequiredService<MailQueue>();
                if (!bulk && maintenance <= DateTimeOffset.UtcNow)
                {
                    await queue.Recover(ct);
                    var moscow = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(3));
                    var day = DateOnly.FromDateTime(moscow.DateTime);
                    if (moscow.Hour >= settings.CleanupHourMoscow && cleaned != day)
                    {
                        await queue.Cleanup(ct);
                        cleaned = day;
                    }
                    maintenance = DateTimeOffset.UtcNow.AddSeconds(15);
                }
                if (bulk && availability.Paused) { await Task.Delay(1000, ct); continue; }
                var lease = Guid.NewGuid();
                var jobs = await queue.Claim(lane, lease, ct);
                if (jobs.Count == 0) { await Task.Delay(settings.PollMs, ct); continue; }
                foreach (var claimed in jobs)
                {
                    ct.ThrowIfCancellationRequested();
                    if (bulk && availability.Paused)
                    {
                        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                        await db.MailJobs.Where(x => x.LockedBy == lease && x.Status == "processing")
                            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "pending")
                                .SetProperty(x => x.LockedBy, (Guid?)null).SetProperty(x => x.LeaseUntil, (DateTimeOffset?)null), ct);
                        break;
                    }
                    await RunOne(claimed.Id, lease, sender, ct);
                    if (bulk) await Task.Delay(settings.BulkDelayMs, ct);
                }
                if (bulk) await sender.DisposeAsync();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                log.LogError("Mail worker {Lane} interrupted: {Error}", lane, ex.GetType().Name);
                await Task.Delay(2000, ct);
            }
        }
    }

    private async Task RunOne(long id, Guid lease, IEmailSender sender, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var job = await db.MailJobs.SingleOrDefaultAsync(j => j.Id == id && j.LockedBy == lease
            && j.Status == "processing" && j.LeaseUntil > DateTimeOffset.UtcNow, ct);
        if (job == null) return;
        var execution = new MailExecution(db, job, sender, settings);
        try
        {
            if (job.ExpiresAt <= DateTimeOffset.UtcNow) throw new InvalidOperationException("Истёк срок отправки.");
            if (availability.Paused) throw new MailConnectionException(new IOException(), true);
            if (job.PasswordTokenId.HasValue)
                await services.GetRequiredService<PasswordSetupService>().ExecutePasswordJob(execution, ct);
            else await services.GetRequiredService<InvitationService>().ExecuteGuestJob(execution, ct);
            availability.Observe(false, settings.PauseSeconds);
        }
        catch (Exception ex)
        {
            log.LogWarning("Mail job {Id}: {Error}", id, ex.GetType().Name);
            await execution.Fail(ex);
            if (execution.ConnectionFailed && !availability.Paused) availability.Observe(true, settings.PauseSeconds);
        }
    }
}
