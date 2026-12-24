using Microsoft.EntityFrameworkCore;
using ParkEase.ParkingLot.Domain.Entities;

namespace ParkEase.ParkingLot.Infrastructure.Data;

public sealed class ParkingLotDbContext : DbContext
{
    public ParkingLotDbContext(DbContextOptions<ParkingLotDbContext> options) : base(options) { }

    public DbSet<ParkingLotEntity> ParkingLots => Set<ParkingLotEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ParkingLotDbContext).Assembly);
    }
}