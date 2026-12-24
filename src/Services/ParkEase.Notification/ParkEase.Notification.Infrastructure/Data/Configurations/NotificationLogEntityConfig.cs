using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.Notification.Domain.Entities;
using ParkEase.Notification.Domain.Enums;

namespace ParkEase.Notification.Infrastructure.Data.Configurations;

public sealed class NotificationLogEntityConfig : IEntityTypeConfiguration<NotificationLog>
{
    public void Configure(EntityTypeBuilder<NotificationLog> builder)
    {
        builder.ToTable("notification_logs");

        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id)
               .HasColumnName("id")
               .ValueGeneratedNever();

        builder.Property(n => n.RecipientEmail)
               .HasColumnName("recipient_email")
               .HasMaxLength(255)
               .IsRequired();

        builder.Property(n => n.EventType)
               .HasColumnName("event_type")
               .HasMaxLength(100)
               .IsRequired();

        builder.Property(n => n.Subject)
               .HasColumnName("subject")
               .HasMaxLength(255)
               .IsRequired();

        builder.Property(n => n.Status)
               .HasColumnName("status")
               .HasMaxLength(20)
               .HasConversion(v => v.ToString(), v => Enum.Parse<NotificationStatus>(v))
               .IsRequired();

        builder.Property(n => n.ErrorMessage)
               .HasColumnName("error_message")
               .HasMaxLength(1000);

        builder.Property(n => n.SentAt)
               .HasColumnName("sent_at")
               .IsRequired();

        builder.Property(n => n.RelatedEntityId)
               .HasColumnName("related_entity_id")
               .IsRequired();

        builder.Property(n => n.Title).HasColumnName("title").HasMaxLength(120);
        builder.Property(n => n.Message).HasColumnName("message").HasMaxLength(300);
        builder.Property(n => n.BookingId).HasColumnName("booking_id");

        builder.HasIndex(n => n.RecipientEmail).HasDatabaseName("ix_notification_logs_recipient_email");
        builder.HasIndex(n => n.RelatedEntityId).HasDatabaseName("ix_notification_logs_related_entity_id");
    }
}
