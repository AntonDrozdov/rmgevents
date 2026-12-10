using Application.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Data.Configurations;

public sealed class GuestPersonConfiguration : IEntityTypeConfiguration<GuestPerson>
{
    public void Configure(EntityTypeBuilder<GuestPerson> b)
    {
        b.ToTable("guests"); b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id");
        b.Property(x => x.Name).HasColumnName("name").HasMaxLength(255).IsRequired();
        b.Property(x => x.Surname).HasColumnName("surname").HasMaxLength(255);
        b.Property(x => x.FirstName).HasColumnName("first_name").HasMaxLength(255);
        b.Property(x => x.Patronymic).HasColumnName("patronymic").HasMaxLength(255);
        b.Property(x => x.Email).HasColumnName("email").HasMaxLength(255);
        b.Property(x => x.Phone).HasColumnName("phone").HasMaxLength(20);
        b.Property(x => x.CreatedAt).HasColumnName("created_at");
        b.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsConcurrencyToken();
        b.Property(x => x.ConsentAcceptedAt).HasColumnName("consent_accepted_at");
        b.Property(x => x.ConsentDocumentId).HasColumnName("consent_document_id");
        b.HasOne<ConsentDocument>().WithMany().HasForeignKey(x => x.ConsentDocumentId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.Email); b.HasIndex(x => x.Name);
    }
}
