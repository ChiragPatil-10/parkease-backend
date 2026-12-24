using Microsoft.EntityFrameworkCore;
using ParkEase.Notification.Domain.Entities;
using ParkEase.Notification.Domain.Interfaces;

namespace ParkEase.Notification.Infrastructure.Data.Repositories;

public sealed class BookingContextRepository : IBookingContextRepository
{
    private readonly NotificationDbContext _db;

    public BookingContextRepository(NotificationDbContext db) => _db = db;

    public async Task<BookingContext?> GetContextAsync(Guid bookingId, CancellationToken ct = default)
    {
        var map = await _db.BookingDriverMaps
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.BookingId == bookingId, ct);

        return map is null
            ? null
            : new BookingContext(map.DriverId, map.LotName, map.SpotNumber, map.TotalAmount);
    }

    public async Task SaveContextAsync(
        Guid bookingId, Guid driverId, string? lotName, string? spotNumber, decimal? totalAmount,
        CancellationToken ct = default)
    {
        var exists = await _db.BookingDriverMaps.AnyAsync(b => b.BookingId == bookingId, ct);
        if (exists)
            return; // idempotent — already recorded (e.g. redelivery); never overwritten

        await _db.BookingDriverMaps.AddAsync(
            BookingDriverMap.Create(bookingId, driverId, lotName, spotNumber, totalAmount), ct);
        await _db.SaveChangesAsync(ct);
    }
}
