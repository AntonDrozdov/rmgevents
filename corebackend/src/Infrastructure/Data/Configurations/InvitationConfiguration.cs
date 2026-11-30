using Application.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using System.Text.RegularExpressions;

namespace Infrastructure.Data.Configurations;

public sealed class InvitationConfiguration : IEntityTypeConfiguration<InvitationTemplate>, IEntityTypeConfiguration<ConsentDocument>, IEntityTypeConfiguration<GuestTicket>
{
    private static void Columns<T>(EntityTypeBuilder<T> builder) where T : class
    {
        foreach (var property in builder.Metadata.GetProperties())
            property.SetColumnName(Regex.Replace(property.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
    }
    public void Configure(EntityTypeBuilder<InvitationTemplate> b)
    {
        b.ToTable("invitation_templates"); b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasMaxLength(10); b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.Text).HasMaxLength(4000); b.Property(x => x.TextColor).HasMaxLength(7);
        b.HasOne<Event>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<ImageEntity>().WithMany().HasForeignKey(x => x.BackgroundImageId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.EventId, x.Kind }).IsUnique().HasFilter("is_default"); Columns(b);
    }
    public void Configure(EntityTypeBuilder<ConsentDocument> b)
    {
        b.ToTable("consent_documents"); b.HasKey(x => x.Id);
        b.Property(x => x.FileName).HasMaxLength(255);
        b.HasOne<Event>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict); Columns(b);
    }
    public void Configure(EntityTypeBuilder<GuestTicket> b)
    {
        b.ToTable("event_guest_tickets"); b.HasKey(x => x.Id);
        b.HasIndex(x => x.GuestId).IsUnique().HasFilter("is_current");
        b.HasOne<Guest>().WithMany().HasForeignKey(x => x.GuestId).OnDelete(DeleteBehavior.Restrict); Columns(b);
        b.Property(x => x.GuestId).HasColumnName("event_guest_id");
    }
}
