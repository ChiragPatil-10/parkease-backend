namespace ParkEase.Payment.Application.Interfaces;

public interface IBookingManagerLookup
{
    /// <summary>
    /// The manager of the lot that was booked, or null when the booking or its lot no longer exists.
    /// Throws when the Booking service cannot answer: the caller must not guess.
    /// </summary>
    Task<Guid?> GetManagerIdAsync(Guid bookingId, CancellationToken ct = default);
}
