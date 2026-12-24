using Microsoft.EntityFrameworkCore;
using ParkEase.Spot.Domain.Entities;

namespace ParkEase.Spot.Infrastructure.Data;

public sealed class SpotDbContext : DbContext
{
    public SpotDbContext(DbContextOptions<SpotDbContext> options) : base(options) { }

    public DbSet<ParkingSpot>   Spots     => Set<ParkingSpot>();
    public DbSet<SpotAuditLog>  AuditLogs => Set<SpotAuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SpotDbContext).Assembly);
    }
}
