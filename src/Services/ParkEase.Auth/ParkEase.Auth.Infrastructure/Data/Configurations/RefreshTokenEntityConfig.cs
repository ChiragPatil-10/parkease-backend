using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.Auth.Domain.Entities;

namespace ParkEase.Auth.Infrastructure.Data.Configurations;

// ── Phase 3 ───────────────────────────────────────────────────────────────

public sealed class RefreshTokenEntityConfig : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens");

        builder.HasKey(t => t.TokenId);

        builder.Property(t => t.TokenId)
               .HasColumnName("token_id")
               .ValueGeneratedNever();

        builder.Property(t => t.UserId)
               .HasColumnName("user_id");

        builder.Property(t => t.TokenHash)
               .HasColumnName("token_hash")
               .HasMaxLength(500)
               .IsRequired();

        builder.HasIndex(t => t.TokenHash)
               .IsUnique()
               .HasDatabaseName("ix_refresh_tokens_token_hash");

        builder.Property(t => t.ExpiresAt)
               .HasColumnName("expires_at")
               .IsRequired();

        builder.Property(t => t.IsRevoked)
               .HasColumnName("is_revoked")
               .HasDefaultValue(false);

        builder.Property(t => t.FamilyId)
               .HasColumnName("family_id");

        builder.HasIndex(t => t.FamilyId)
               .HasDatabaseName("ix_refresh_tokens_family_id");

        builder.Property(t => t.RotatedAt)
               .HasColumnName("rotated_at");

        // Two requests cannot both exchange the same token (PostgreSQL xmin system column).
        builder.Property(t => t.XMin).HasColumnName("xmin").IsRowVersion();

        builder.Property(t => t.CreatedAt)
               .HasColumnName("created_at");

        builder.HasOne(t => t.User)
               .WithMany(u => u.RefreshTokens)
               .HasForeignKey(t => t.UserId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}
