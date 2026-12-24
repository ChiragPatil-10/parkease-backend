using ParkEase.Booking.Application.DTOs;

namespace ParkEase.Booking.Application.Interfaces;

public interface ISpotServiceClient
{
    /// <summary>
    /// Reserves the spot and records <paramref name="bookingId"/> as its holder. Reserving again with the
    /// same booking id succeeds (idempotent retry); another holder fails.
    /// </summary>
    Task<SpotDto> ReserveAsync(Guid spotId, Guid actorId, Guid bookingId, CancellationToken ct = default);

    /// <summary>
    /// Marks the spot occupied for the booking that holds it. Occupying again with the same booking id succeeds
    /// (idempotent retry). Throws <see cref="InvalidOperationException"/> (HTTP 409) when the spot is not reserved
    /// or another booking holds it.
    /// </summary>
    Task<SpotDto> OccupyAsync(Guid spotId, Guid actorId, Guid bookingId, CancellationToken ct = default);

    /// <summary>
    /// Guarded release: only frees the spot when this booking holds it (or the spot has no recorded holder).
    /// An already Available spot is a plain success. Throws <see cref="SpotNotHeldException"/> when another
    /// booking holds the spot; callers treat that as "nothing to release".
    /// </summary>
    Task<SpotDto> ReleaseAsync(Guid spotId, Guid actorId, Guid bookingId, CancellationToken ct = default);

    Task<SpotDto?> GetSpotAsync(Guid spotId, CancellationToken ct = default);
}

/// <summary>The spot is held by a different booking, so this booking's release did nothing.</summary>
public sealed class SpotNotHeldException : Exception
{
    public SpotNotHeldException(Guid spotId, Guid bookingId)
        : base($"Spot {spotId} is not held by booking {bookingId}.")
    {
        SpotId    = spotId;
        BookingId = bookingId;
    }

    public Guid SpotId    { get; }
    public Guid BookingId { get; }
}
