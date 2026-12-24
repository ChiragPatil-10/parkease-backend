using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;

namespace ParkEase.Auth.Infrastructure.Data.Configurations;

public sealed class UserEntityConfig : IEntityTypeConfiguration<User>
{
       public void Configure(EntityTypeBuilder<User> builder)
       {
              builder.ToTable("users");

              builder.HasKey(u => u.UserId);
              builder.Property(u => u.UserId)
                     .HasColumnName("user_id")
                     .ValueGeneratedNever();

              builder.Property(u => u.FullName)
                     .HasColumnName("full_name")
                     .HasMaxLength(100)
                     .IsRequired();

              builder.Property(u => u.Email)
                     .HasColumnName("email")
                     .HasMaxLength(200)
                     .IsRequired();

              builder.HasIndex(u => u.Email)
                     .IsUnique()
                     .HasDatabaseName("ix_users_email");

              // Phase 5: nullable — OAuth users have no password
              builder.Property(u => u.PasswordHash)
                     .HasColumnName("password_hash")
                     .HasMaxLength(500);

              builder.Property(u => u.Phone)
                     .HasColumnName("phone")
                     .HasMaxLength(20);

              builder.Property(u => u.Role)
                     .HasColumnName("role")
                     .HasMaxLength(20)
                     .IsRequired()
                     .HasConversion(
                         r => r.ToString(),
                         v => Enum.Parse<UserRole>(v));

              builder.Property(u => u.IsActive)
                     .HasColumnName("is_active")
                     .HasDefaultValue(true);

              // Phase 2
              builder.Property(u => u.ProfilePicUrl)
                     .HasColumnName("profile_pic_url")
                     .HasMaxLength(500);

              // Phase 5
              builder.Property(u => u.OAuthProvider)
                     .HasColumnName("oauth_provider")
                     .HasMaxLength(50);

              builder.Property(u => u.OAuthId)
                     .HasColumnName("oauth_id")
                     .HasMaxLength(200);

              builder.Property(u => u.CreatedAt)
                     .HasColumnName("created_at")
                     .IsRequired()
                     .HasDefaultValueSql("NOW()");

              builder.Property(u => u.UpdatedAt)
                     .HasColumnName("updated_at")
                     .IsRequired()
                     .HasDefaultValueSql("NOW()");

              // Phase 3: navigation
              builder.HasMany(u => u.RefreshTokens)
                     .WithOne(t => t.User)
                     .HasForeignKey(t => t.UserId)
                     .OnDelete(DeleteBehavior.Cascade);
       }
}