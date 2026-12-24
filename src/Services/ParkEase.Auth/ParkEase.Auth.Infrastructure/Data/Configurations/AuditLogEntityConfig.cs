using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.Auth.Domain.Entities;
 
namespace ParkEase.Auth.Infrastructure.Data.Configurations;

public sealed class AuditLogEntityConfig : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs");
        builder.HasKey(a => a.LogId);
 
        builder.Property(a => a.LogId).HasColumnName("log_id").ValueGeneratedNever();
        builder.Property(a => a.ActorId).HasColumnName("actor_id");
        builder.Property(a => a.Action).HasColumnName("action").HasMaxLength(100).IsRequired();
        builder.Property(a => a.TargetType).HasColumnName("target_type").HasMaxLength(50).IsRequired();
        builder.Property(a => a.TargetId).HasColumnName("target_id");
        builder.Property(a => a.BeforeStateJson).HasColumnName("before_state").HasColumnType("jsonb");
        builder.Property(a => a.AfterStateJson).HasColumnName("after_state").HasColumnType("jsonb");
        builder.Property(a => a.IpAddress).HasColumnName("ip_address").HasMaxLength(45);
        builder.Property(a => a.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
    }
}