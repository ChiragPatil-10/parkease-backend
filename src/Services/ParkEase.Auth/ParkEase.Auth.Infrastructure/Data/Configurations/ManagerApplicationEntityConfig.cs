using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;

namespace ParkEase.Auth.Infrastructure.Data.Configurations;

public sealed class ManagerApplicationEntityConfig : IEntityTypeConfiguration<ManagerApplication>
{
    public void Configure(EntityTypeBuilder<ManagerApplication> builder)
    {
        builder.ToTable("manager_applications");

        builder.HasKey(a => a.ApplicationId);
        builder.Property(a => a.ApplicationId)
               .HasColumnName("application_id")
               .ValueGeneratedNever();

        builder.Property(a => a.UserId)
               .HasColumnName("user_id")
               .IsRequired();

        builder.Property(a => a.FullName)
               .HasColumnName("full_name")
               .HasMaxLength(100)
               .IsRequired();

        builder.Property(a => a.Email)
               .HasColumnName("email")
               .HasMaxLength(200)
               .IsRequired();

        builder.Property(a => a.Phone)
               .HasColumnName("phone")
               .HasMaxLength(20)
               .IsRequired();

        builder.Property(a => a.BusinessName)
               .HasColumnName("business_name")
               .HasMaxLength(200)
               .IsRequired();

        builder.Property(a => a.ParkingAddress)
               .HasColumnName("parking_address")
               .HasMaxLength(500)
               .IsRequired();

        builder.Property(a => a.Status)
               .HasColumnName("status")
               .HasMaxLength(20)
               .IsRequired()
               .HasConversion(
                   s => s.ToString(),
                   v => Enum.Parse<ApplicationStatus>(v));

        builder.Property(a => a.Feedback)
               .HasColumnName("feedback")
               .HasMaxLength(500)
               .IsRequired(false);

        builder.Property(a => a.CreatedAt)
               .HasColumnName("created_at")
               .IsRequired()
               .HasDefaultValueSql("NOW()");

        builder.Property(a => a.UpdatedAt)
               .HasColumnName("updated_at")
               .IsRequired()
               .HasDefaultValueSql("NOW()");

        // FK → users.user_id
        builder.HasOne(a => a.User)
               .WithMany()
               .HasForeignKey(a => a.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        // Index for fast lookup by status (admin will filter by Pending)
        builder.HasIndex(a => a.Status)
               .HasDatabaseName("ix_manager_applications_status");
    }
}