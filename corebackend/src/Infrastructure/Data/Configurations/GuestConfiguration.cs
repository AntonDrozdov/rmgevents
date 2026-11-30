using Application.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Data.Configurations;

public sealed class GuestConfiguration : IEntityTypeConfiguration<Guest>
{
    public void Configure(EntityTypeBuilder<Guest> builder)
    {
        builder.ToTable("event_guests");
        builder.Property(x => x.PersonId).HasColumnName("guest_id");
        builder.HasOne(x => x.Person).WithMany(x => x.Participations).HasForeignKey(x => x.PersonId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(x => x.Person).AutoInclude();
        builder.HasIndex(x => new { x.EventId, x.PersonId }).IsUnique();
        builder.Ignore(x => x.Name); builder.Ignore(x => x.Email); builder.Ignore(x => x.Phone);
        builder.Ignore(x => x.ConsentAcceptedAt); builder.Ignore(x => x.ConsentDocumentId);
        builder.Property(x => x.PlacementId).HasColumnName("placement_id");
        builder.Property(x => x.PlacementSeatNumber).HasColumnName("placement_seat_number");
        builder.HasOne<Placement>().WithMany().HasForeignKey(x => x.PlacementId).OnDelete(DeleteBehavior.SetNull);
        
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ManagerApproved).HasColumnName("manager_approved");
        builder.Property(x => x.InvitationTokenHash).HasColumnName("invitation_token_hash").HasMaxLength(64);
        builder.HasIndex(x => x.InvitationTokenHash).IsUnique().HasFilter("invitation_token_hash IS NOT NULL");
        builder.Property(x => x.InvitationEmail).HasColumnName("invitation_email").HasMaxLength(255);
        builder.Property(x => x.InvitationPageSnapshot).HasColumnName("invitation_page_snapshot");
        builder.Property(x => x.InvitationTicketSnapshot).HasColumnName("invitation_ticket_snapshot");
        builder.Property(x => x.InvitationSentAt).HasColumnName("invitation_sent_at");
        builder.Property(x => x.InvitationResponseAt).HasColumnName("invitation_response_at");
        builder.Property(x => x.DeliveryOwnerGuestId).HasColumnName("delivery_owner_event_guest_id");
        builder.Property(x => x.TicketSentAt).HasColumnName("ticket_sent_at");
        builder.HasOne<Guest>().WithMany().HasForeignKey(x => x.DeliveryOwnerGuestId).OnDelete(DeleteBehavior.SetNull);

        builder.Property(x => x.PublicId)
            .HasColumnName("public_id")
            .IsRequired();

        builder.HasIndex(x => x.PublicId)
            .IsUnique();
        
        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedOnAdd();
        
        builder.Property(x => x.EventId)
            .HasColumnName("event_id")
            .IsRequired();
        
        builder.Property(x => x.GroupId)
            .HasColumnName("group_id")
            .IsRequired();

        builder.Property(x => x.ParentGuestId)
            .HasColumnName("parent_event_guest_id");
        
        builder.Property(x => x.CreatedByUserId)
            .HasColumnName("created_by_user_id")
            .IsRequired();
        
        builder.Property(x => x.Status)
            .HasColumnName("status")
            .IsRequired()
            .HasMaxLength(30)
            .HasDefaultValue("saved");
        
        builder.Property(x => x.Meta)
            .HasColumnName("meta")
            .HasColumnType("jsonb");
        
        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at");
        
        builder.Property(x => x.ApprovedAt)
            .HasColumnName("approved_at");

        builder.Property(x => x.IsDeleted)
            .HasColumnName("is_deleted")
            .HasDefaultValue(false);
        builder.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        builder.Property(x => x.DeletedByUserId).HasColumnName("deleted_by_user_id");

        builder.HasOne(x => x.Event)
            .WithMany(x => x.Guests)
            .HasForeignKey(x => x.EventId)
            .OnDelete(DeleteBehavior.Cascade);
        
        builder.HasOne(x => x.Group)
            .WithMany(x => x.Guests)
            .HasForeignKey(x => x.GroupId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ParentGuest)
            .WithMany(x => x.Companions)
            .HasForeignKey(x => x.ParentGuestId)
            .OnDelete(DeleteBehavior.Restrict);
        
        builder.HasOne(x => x.CreatedByUser)
            .WithMany(x => x.CreatedGuests)
            .HasForeignKey(x => x.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.DeletedByUser)
            .WithMany()
            .HasForeignKey(x => x.DeletedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasQueryFilter(x => !x.IsDeleted);

        builder.HasIndex(x => new { x.EventId, x.CreatedAt })
            .HasDatabaseName("IX_guests_event_id_created_at");

        builder.HasIndex(x => new { x.EventId, x.Status, x.CreatedAt })
            .HasDatabaseName("IX_guests_event_id_status_created_at");

        builder.HasIndex(x => new { x.EventId, x.IsDeleted })
            .HasDatabaseName("IX_guests_event_id_is_deleted");

        builder.HasIndex(x => x.ParentGuestId)
            .HasDatabaseName("IX_guests_parent_guest_id");

        builder.HasIndex(x => new { x.PlacementId, x.PlacementSeatNumber })
            .IsUnique()
            .HasFilter("placement_id IS NOT NULL AND placement_seat_number IS NOT NULL");
    }
}
