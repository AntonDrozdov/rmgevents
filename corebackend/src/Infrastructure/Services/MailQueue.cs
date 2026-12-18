using Application.Entities;
using Application.Services;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Infrastructure.Services;

public sealed class MailQueueOptions
{
    public int InteractiveTtlSeconds { get; set; } = 120;
    public int BulkTtlSeconds { get; set; } = 7200;
    public int[] RetryMinutes { get; set; } = [1, 5, 15, 30];
    public int BatchSize { get; set; } = 50;
    public int BulkDelayMs { get; set; } = 200;
    public int PollMs { get; set; } = 500;
    public int LeaseSeconds { get; set; } = 120;
    public int CleanupHourMoscow { get; set; } = 3;
    public int CleanupBatchSize { get; set; } = 1000;
    public int PauseSeconds { get; set; } = 60;
}

public sealed class MailQueue(ApplicationDbContext db, IOptions<MailQueueOptions> options)
{
    private readonly MailQueueOptions settings = options.Value;
    public async Task<(long Id, bool Added)> Enqueue(MailJob job, CancellationToken ct)
    {
        var bulk = job.QueueType == "bulk";
        var ttl = bulk ? settings.BulkTtlSeconds : settings.InteractiveTtlSeconds;
        var attempts = bulk ? settings.RetryMinutes.Length + 1 : 1;
        // A conflict never changes the original sender, selection or lifetime.
        var ids = await db.Database.SqlQuery<long>($"""
            INSERT INTO corebackend.mail_queue
              (queue_type, mail_type, status, idempotency_key, event_id, event_guest_id, initiated_by_user_id,
               initiated_by_login_id, password_token_id, recipient_email, companion_ids, invitation_hash, attempt_count,
               max_attempts, created_at, available_at, expires_at)
            VALUES ({job.QueueType}, {job.MailType}, 'pending', {job.IdempotencyKey}, {job.EventId},
              {job.EventGuestId}, {job.InitiatedByUserId}, {job.InitiatedByLoginId}, {job.PasswordTokenId},
              {job.RecipientEmail}, {job.CompanionIds}, {job.InvitationHash}, 0, {attempts}, now(), now(), now()+make_interval(secs=>{ttl}))
            ON CONFLICT DO NOTHING RETURNING id AS "Value"
            """).ToListAsync(ct);
        if (ids.Count > 0) return (ids[0], true);
        var existing = await db.MailJobs.Where(x => x.IdempotencyKey == job.IdempotencyKey && x.CompletedAt == null)
            .Select(x => x.Id).FirstOrDefaultAsync(ct);
        return (existing, false);
    }

    public async Task<List<MailJob>> Claim(string lane, Guid lease, CancellationToken ct)
    {
        var size = lane == "bulk" ? Math.Clamp(settings.BatchSize, 1, 50) : 1;
        return await db.MailJobs.FromSqlInterpolated($"""
            WITH picked AS (
              SELECT id FROM corebackend.mail_queue
              WHERE queue_type={lane} AND status IN ('pending','retry')
                AND available_at<=now() AND expires_at>now()
              ORDER BY available_at,id LIMIT {size} FOR UPDATE SKIP LOCKED
            )
            UPDATE corebackend.mail_queue q SET status='processing',locked_by={lease},
                lease_until=now()+make_interval(secs=>{settings.LeaseSeconds})
            FROM picked WHERE q.id=picked.id RETURNING q.*
            """).AsNoTracking().ToListAsync(ct);
    }

    public async Task Recover(CancellationToken ct)
    {
        // A sending row is committed atomically with the attempt counter. Never replay it blindly.
        await db.Database.ExecuteSqlRawAsync("""
            WITH stale AS (
              SELECT id FROM corebackend.mail_queue WHERE status='processing' AND lease_until<=now()
              FOR UPDATE SKIP LOCKED
            ), guests AS (
              UPDATE corebackend.event_guest_mail_attempts SET status='unknown',completed_at=now()
              WHERE mail_queue_id IN (SELECT id FROM stale) AND status='sending' RETURNING mail_queue_id
            ), passwords AS (
              UPDATE corebackend.password_mail_attempts SET status='unknown',completed_at=now()
              WHERE mail_queue_id IN (SELECT id FROM stale) AND status='sending' RETURNING mail_queue_id
            )
            UPDATE corebackend.mail_queue SET locked_by=NULL,lease_until=NULL,
              status=CASE WHEN id IN (SELECT mail_queue_id FROM guests UNION ALL SELECT mail_queue_id FROM passwords)
                THEN 'unknown' ELSE 'pending' END,
              completed_at=CASE WHEN id IN (SELECT mail_queue_id FROM guests UNION ALL SELECT mail_queue_id FROM passwords)
                THEN now() END
            WHERE id IN (SELECT id FROM stale);
            UPDATE corebackend.mail_queue SET status='cancelled',completed_at=now(),last_error='Истёк срок отправки.'
            WHERE status IN ('pending','retry') AND expires_at<=now();
            """, ct);
    }

    public async Task Cleanup(CancellationToken ct)
    {
        int count;
        do
        {
            count = await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM corebackend.mail_queue WHERE id IN (
                    SELECT id FROM corebackend.mail_queue WHERE completed_at < now()-interval '5 minutes'
                    AND status IN ('completed','cancelled','failed','unknown')
                    ORDER BY completed_at LIMIT {settings.CleanupBatchSize} FOR UPDATE SKIP LOCKED)
                """, ct);
        } while (count > 0);
    }
}
