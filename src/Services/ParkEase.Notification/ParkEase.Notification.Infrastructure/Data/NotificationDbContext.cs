using Microsoft.EntityFrameworkCore;
using ParkEase.Notification.Domain.Entities;

namespace ParkEase.Notification.Infrastructure.Data;

public sealed class NotificationDbContext : DbContext
{
    public NotificationDbContext(DbContextOptions<NotificationDbContext> options) : base(options) { }

    public DbSet<NotificationLog>    NotificationLogs  => Set<NotificationLog>();
    public DbSet<BookingDriverMap>   BookingDriverMaps => Set<BookingDriverMap>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NotificationDbContext).Assembly);
    }
}
