using Application.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using System.Text.RegularExpressions;

namespace Infrastructure.Data.Configurations;

public sealed class GuestMailConfiguration : IEntityTypeConfiguration<GuestMailAttempt>, IEntityTypeConfiguration<GuestMailAttachment>, IEntityTypeConfiguration<MailJob>, IEntityTypeConfiguration<PasswordMailAttempt>
{
    public void Configure(EntityTypeBuilder<MailJob> b)
    {
        b.ToTable("mail_queue");
        foreach (var p in b.Metadata.GetProperties()) p.SetColumnName(Regex.Replace(p.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
        b.HasIndex(x => x.IdempotencyKey).IsUnique().HasFilter("status IN ('pending','processing','retry')");
        b.HasIndex(x => new { x.QueueType, x.AvailableAt, x.Id }).HasFilter("status IN ('pending','retry')");
        b.HasIndex(x => x.LeaseUntil).HasFilter("status = 'processing'");
        b.HasIndex(x => x.CompletedAt);
        b.Property(x => x.LockedBy).IsConcurrencyToken();
    }
    public void Configure(EntityTypeBuilder<PasswordMailAttempt> b)
    {
        b.ToTable("password_mail_attempts");
        foreach (var p in b.Metadata.GetProperties()) p.SetColumnName(Regex.Replace(p.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
        b.HasOne<MailJob>().WithMany().HasForeignKey(x => x.MailQueueId).OnDelete(DeleteBehavior.SetNull);
    }
    public void Configure(EntityTypeBuilder<GuestMailAttempt> b)
    {
        b.HasOne<MailJob>().WithMany().HasForeignKey(x => x.MailQueueId).OnDelete(DeleteBehavior.SetNull);
        b.ToTable("event_guest_mail_attempts"); b.HasKey(x => x.Id);
        foreach (var p in b.Metadata.GetProperties()) p.SetColumnName(Regex.Replace(p.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
        b.Property(x => x.GuestId).HasColumnName("event_guest_id");
        b.Property(x => x.MailType).HasMaxLength(20); b.Property(x => x.Status).HasMaxLength(20);
        b.Property(x => x.RecipientEmail).HasMaxLength(255); b.Property(x => x.ErrorCode).HasMaxLength(80); b.Property(x => x.ErrorMessage).HasMaxLength(1000);
        b.HasOne<Guest>().WithMany().HasForeignKey(x => x.GuestId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.InitiatedByUserId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<GuestMailAttempt>().WithMany().HasForeignKey(x => x.RetryOfId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.GuestId, x.StartedAt });
    }
    public void Configure(EntityTypeBuilder<GuestMailAttachment> b)
    {
        b.ToTable("event_guest_mail_attachments"); b.HasKey(x => new { x.MailAttemptId, x.TicketId });
        b.Property(x => x.MailAttemptId).HasColumnName("mail_attempt_id"); b.Property(x => x.TicketId).HasColumnName("ticket_id");
        b.HasOne(x => x.MailAttempt).WithMany(x => x.Attachments).HasForeignKey(x => x.MailAttemptId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Ticket).WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Restrict);
    }
}
