using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;

namespace ParkEase.Booking.Domain.Interfaces;

public interface IBookingRepository
{
    Task<BookingEntity?> GetByIdAsync(Guid bookingId, CancellationToken ct = default);
    Task<IEnumerable<BookingEntity>> GetByDriverIdAsync(Guid driverId, CancellationToken ct = default);
    Task<IEnumerable<BookingEntity>> GetByLotIdAsync(Guid lotId, CancellationToken ct = default);
    /// <summary>
    /// A page of the lot's bookings, newest first (then by BookingId), never including Pending bookings.
    /// Filtering and paging run in the database. <paramref name="status"/> must not be Pending.
    /// </summary>
    Task<IReadOnlyList<BookingEntity>> GetByLotPagedAsync(
        Guid lotId, BookingStatus? status, int page, int pageSize, CancellationToken ct = default);
    Task<int> CountActiveByVehicleIdAsync(Guid vehicleId, CancellationToken ct = default);
    Task<BookingEntity?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken ct = default);
    /// <summary>Bookings still Pending that were created before <paramref name="cutoffUtc"/>, oldest first.</summary>
    Task<IReadOnlyList<BookingEntity>> GetPendingCreatedBeforeAsync(DateTime cutoffUtc, int take, CancellationToken ct = default);
    Task AddAsync(BookingEntity booking, CancellationToken ct = default);
    Task UpdateAsync(BookingEntity booking, CancellationToken ct = default);
}
