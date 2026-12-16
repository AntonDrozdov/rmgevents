using Application.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Data.Configurations;

public sealed class PasswordSetupTokenConfiguration : IEntityTypeConfiguration<PasswordSetupToken>
{
    public void Configure(EntityTypeBuilder<PasswordSetupToken> builder)
    {
        builder.ToTable("password_setup_tokens");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
        builder.Property(x => x.LoginId).HasColumnName("login_id");
        builder.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
        builder.Property(x => x.Purpose).HasColumnName("purpose").HasMaxLength(32).IsRequired();
        builder.Property(x => x.RecipientEmail).HasColumnName("recipient_email").HasMaxLength(255).IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.ExpiresAt).HasColumnName("expires_at");
        builder.Property(x => x.UsedAt).HasColumnName("used_at");
        builder.Property(x => x.InvalidatedAt).HasColumnName("invalidated_at");
        builder.Property(x => x.EmailSentAt).HasColumnName("email_sent_at");
        builder.Property(x => x.SendError).HasColumnName("send_error").HasMaxLength(1000);
        builder.Property(x => x.InitiatedByLoginId).HasColumnName("initiated_by_login_id");

        builder.HasOne(x => x.Login)
            .WithMany(x => x.PasswordSetupTokens)
            .HasForeignKey(x => x.LoginId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.TokenHash).IsUnique();
        builder.HasIndex(x => new { x.LoginId, x.CreatedAt });
    }
}
