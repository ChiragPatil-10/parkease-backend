namespace ParkEase.Notification.Domain.Interfaces;

/// <summary>Display context cached per booking. Lot, spot and amount are null for old rows.</summary>
public sealed record BookingContext(Guid DriverId, string? LotName, string? SpotNumber, decimal? TotalAmount);

/// <summary>See BookingDriverMap for why this exists.</summary>
public interface IBookingContextRepository
{
    /// <summary>Null when this service never saw BookingCreatedEvent for the booking.</summary>
    Task<BookingContext?> GetContextAsync(Guid bookingId, CancellationToken ct = default);

    /// <summary>
    /// Idempotent — safe to call again for the same BookingId (e.g. on redelivery);
    /// an existing row is never overwritten.
    /// </summary>
    Task SaveContextAsync(
        Guid bookingId, Guid driverId, string? lotName, string? spotNumber, decimal? totalAmount,
        CancellationToken ct = default);
}
