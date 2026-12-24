using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.Spot.Domain.Entities;

namespace ParkEase.Spot.Infrastructure.Data.Configurations;

public sealed class SpotAuditLogEntityConfig : IEntityTypeConfiguration<SpotAuditLog>
{
    public void Configure(EntityTypeBuilder<SpotAuditLog> builder)
    {
        builder.ToTable("audit_logs");

        builder.HasKey(l => l.LogId);
        builder.Property(l => l.LogId)
               .HasColumnName("log_id")
               .ValueGeneratedNever();

        builder.Property(l => l.ActorId)
               .HasColumnName("actor_id")
               .IsRequired();

        builder.Property(l => l.Action)
               .HasColumnName("action")
               .HasMaxLength(100)
               .IsRequired();

        builder.Property(l => l.TargetType)
               .HasColumnName("target_type")
               .HasMaxLength(100)
               .IsRequired();

        builder.Property(l => l.TargetId)
               .HasColumnName("target_id")
               .IsRequired();

        builder.Property(l => l.BeforeStateJson)
               .HasColumnName("before_state_json");

        builder.Property(l => l.AfterStateJson)
               .HasColumnName("after_state_json");

        builder.Property(l => l.IpAddress)
               .HasColumnName("ip_address")
               .HasMaxLength(50);

        builder.Property(l => l.CreatedAt)
               .HasColumnName("created_at")
               .IsRequired()
               .HasDefaultValueSql("NOW()");
    }
}
