using ParkEase.Booking.Application.DTOs;

namespace ParkEase.Booking.Application.Interfaces;

public interface IBookingService
{
    /// <summary>
    /// Validates the vehicle via IVehicleServiceClient, checks IdempotencyKey against Redis
    /// (namespace "idempotency:http:{IdempotencyKey}") to prevent double-submit, then starts
    /// the BookingFulfillmentStateMachine saga via CreateBookingCommand.
    /// WasReplay is true when an existing booking for this IdempotencyKey was returned
    /// instead of a new one being created.
    /// </summary>
    Task<(BookingResponse Booking, bool WasReplay)> CreateAsync(Guid driverId, CreateBookingRequest req, CancellationToken ct = default);

    Task<BookingResponse> GetByIdAsync(Guid bookingId, Guid requesterId, CancellationToken ct = default);
    /// <summary>
    /// A page of the driver's bookings, newest first. No total: a full page means there may be another one.
    /// Throws ArgumentException for an unknown status.
    /// </summary>
    Task<IReadOnlyList<BookingResponse>> GetByDriverAsync(
        Guid driverId, string? status, int page, int pageSize, CancellationToken ct = default);
    /// <summary>
    /// Manager view of a lot's bookings. Throws KeyNotFoundException (same message) when the lot is missing
    /// or not owned by <paramref name="managerId"/>, ArgumentException for an unknown or Pending status filter,
    /// and lets any other lot-lookup failure propagate (fail closed). Pending bookings are never returned.
    /// </summary>
    Task<IReadOnlyList<ManagerLotBookingResponse>> GetByLotAsync(
        Guid lotId, Guid managerId, string? status, int page, int pageSize, CancellationToken ct = default);

    /// <summary>
    /// Synchronous, in-the-moment state transition (not a saga step). Calls
    /// ISpotServiceClient.OccupyAsync directly so failure surfaces immediately to the
    /// driver standing at the gate, rather than asynchronously through a saga event.
    /// </summary>
    Task<BookingResponse> CheckInAsync(Guid bookingId, Guid driverId, CancellationToken ct = default);

    /// <summary>Triggers the saga's completion path (Completing → Completed).</summary>
    Task<BookingResponse> CheckOutAsync(Guid bookingId, Guid driverId, CancellationToken ct = default);

    /// <summary>Triggers the saga's cancellation/compensation path.</summary>
    Task<BookingResponse> CancelAsync(Guid bookingId, Guid driverId, string? reason, CancellationToken ct = default);

    /// <summary>Backs GET /internal/bookings/vehicle/{vehicleId}/active-count for Vehicle Service.</summary>
    Task<ActiveBookingsCheck> CheckActiveBookingsAsync(Guid vehicleId, CancellationToken ct = default);

    /// <summary>The manager of the booked lot, or null when the booking or its lot does not exist.</summary>
    Task<Guid?> GetManagerIdAsync(Guid bookingId, CancellationToken ct = default);

    /// <summary>Asked by ParkingLot before a lot is deleted.</summary>
    Task<ActiveBookingsCheck> CheckActiveLotBookingsAsync(Guid lotId, CancellationToken ct = default);
}
