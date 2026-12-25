using MassTransit;
using Microsoft.EntityFrameworkCore;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Infrastructure.Sagas;

namespace ParkEase.Booking.Infrastructure.Data;

public sealed class BookingDbContext : DbContext
{
    public BookingDbContext(DbContextOptions<BookingDbContext> options) : base(options) { }

    public DbSet<BookingEntity> Bookings => Set<BookingEntity>();

    // Saga instance storage — lives in the same DbContext as the aggregate per
    // design (see BookingFulfillmentStateMachine registration in ServiceCollectionExtensions).
    public DbSet<BookingState> BookingStates => Set<BookingState>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BookingDbContext).Assembly);

        // Messages waiting to be sent, stored in the same transaction as the booking (see BookingOutbox).
        modelBuilder.AddTransactionalOutboxEntities();
    }
}
