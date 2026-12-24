using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.Auth.Domain.Entities;

namespace ParkEase.Auth.Infrastructure.Data.Configurations;

public sealed class PasswordResetTokenEntityConfig : IEntityTypeConfiguration<PasswordResetToken>
{
    public void Configure(EntityTypeBuilder<PasswordResetToken> builder)
    {
        builder.ToTable("password_reset_tokens");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.Id)
               .HasColumnName("id")
               .ValueGeneratedNever();

        builder.Property(t => t.UserId)
               .HasColumnName("user_id");

        builder.Property(t => t.TokenHash)
               .HasColumnName("token_hash")
               .HasMaxLength(100)
               .IsRequired();

        builder.Property(t => t.ExpiresAt)
               .HasColumnName("expires_at")
               .IsRequired();

        builder.Property(t => t.UsedAt)
               .HasColumnName("used_at");

        builder.Property(t => t.CreatedAt)
               .HasColumnName("created_at")
               .IsRequired();

        builder.HasIndex(t => t.TokenHash)
               .IsUnique()
               .HasDatabaseName("ix_password_reset_tokens_token_hash");

        builder.HasIndex(t => t.UserId)
               .HasDatabaseName("ix_password_reset_tokens_user_id");

        builder.HasOne<User>()
               .WithMany()
               .HasForeignKey(t => t.UserId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}
