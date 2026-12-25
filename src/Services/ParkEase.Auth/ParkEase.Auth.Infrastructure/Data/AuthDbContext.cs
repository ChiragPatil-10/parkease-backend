using MassTransit;
using Microsoft.EntityFrameworkCore;
using ParkEase.Auth.Domain.Entities;

namespace ParkEase.Auth.Infrastructure.Data;

public sealed class AuthDbContext : DbContext
{
    public AuthDbContext(DbContextOptions<AuthDbContext> options) : base(options) { }

    // Phase 1
    public DbSet<User> Users => Set<User>();

    // Phase 3
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<LoginFailures> LoginFailures => Set<LoginFailures>();

    // Password reset
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    // Phase 4
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    // Manager onboarding
    public DbSet<ManagerApplication> ManagerApplications => Set<ManagerApplication>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AuthDbContext).Assembly);

        // Events waiting to be sent, stored in the same transaction as the change they report (see AuthOutbox).
        modelBuilder.AddTransactionalOutboxEntities();
    }
}