using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;

namespace ParkEase.Booking.Domain.Interfaces;

public interface IBookingRepository
{
    Task<BookingEntity?> GetByIdAsync(Guid bookingId, CancellationToken ct = default);
    /// <summary>A page of the driver's bookings, newest first (then by BookingId), in every status.</summary>
    Task<IReadOnlyList<BookingEntity>> GetByDriverPagedAsync(
        Guid driverId, BookingStatus? status, int page, int pageSize, CancellationToken ct = default);
    /// <summary>
    /// A page of the lot's bookings, newest first (then by BookingId), never including Pending bookings.
    /// Filtering and paging run in the database. <paramref name="status"/> must not be Pending.
    /// </summary>
    Task<IReadOnlyList<BookingEntity>> GetByLotPagedAsync(
        Guid lotId, BookingStatus? status, int page, int pageSize, CancellationToken ct = default);
    Task<int> CountActiveByVehicleIdAsync(Guid vehicleId, CancellationToken ct = default);
    Task<int> CountActiveByLotIdAsync(Guid lotId, CancellationToken ct = default);
    /// <summary>The driver's own booking with this key. Another driver's booking is never returned.</summary>
    Task<BookingEntity?> GetByIdempotencyKeyAsync(Guid driverId, string idempotencyKey, CancellationToken ct = default);
    /// <summary>Bookings still Pending that were created before <paramref name="cutoffUtc"/>, oldest first.</summary>
    Task<IReadOnlyList<BookingEntity>> GetPendingCreatedBeforeAsync(DateTime cutoffUtc, int take, CancellationToken ct = default);
    /// <summary>
    /// Confirmed bookings (never checked in) whose paid hours ended before <paramref name="nowUtc"/>, oldest first.
    /// A booking without a stored end counts when it started before <paramref name="unknownEndCutoffUtc"/>.
    /// </summary>
    Task<IReadOnlyList<BookingEntity>> GetMissedAsync(
        DateTime nowUtc, DateTime unknownEndCutoffUtc, int take, CancellationToken ct = default);
    /// <summary>
    /// Stores a new booking. Throws <see cref="Exceptions.VehicleAlreadyBookedException"/> when the vehicle has an
    /// active booking (also when two requests arrive together) and
    /// <see cref="Exceptions.DuplicateIdempotencyKeyException"/> when the key is already stored.
    /// </summary>
    Task AddAsync(BookingEntity booking, CancellationToken ct = default);
    Task UpdateAsync(BookingEntity booking, CancellationToken ct = default);
}
