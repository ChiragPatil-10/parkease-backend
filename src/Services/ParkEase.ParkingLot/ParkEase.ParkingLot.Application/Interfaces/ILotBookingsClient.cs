namespace ParkEase.ParkingLot.Application.Interfaces;

public interface ILotBookingsClient
{
    /// <summary>
    /// How many bookings of this lot are still active (waiting for payment, paid, or parked right now).
    /// Throws when the Booking service cannot answer: the caller must not guess.
    /// </summary>
    Task<int> CountActiveAsync(Guid lotId, CancellationToken ct = default);
}
