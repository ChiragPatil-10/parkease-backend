using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.Auth.Domain.Entities;

namespace ParkEase.Auth.Infrastructure.Data.Configurations;

public sealed class LoginFailuresEntityConfig : IEntityTypeConfiguration<LoginFailures>
{
    public void Configure(EntityTypeBuilder<LoginFailures> builder)
    {
        builder.ToTable("login_failures");
        builder.HasKey(f => f.EmailHash);
        builder.Property(f => f.EmailHash).HasColumnName("email_hash").HasMaxLength(64);
        builder.Property(f => f.Count).HasColumnName("count");
        builder.Property(f => f.WindowStartedAt).HasColumnName("window_started_at");
        builder.HasIndex(f => f.WindowStartedAt).HasDatabaseName("ix_login_failures_window_started_at");
    }
}
