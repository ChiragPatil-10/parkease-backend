using ParkEase.Spot.Application.DTOs;
using ParkEase.Spot.Domain.Enums;

namespace ParkEase.Spot.Application.Interfaces;

public interface ISpotService
{
    Task<SpotResponse> CreateAsync(Guid requesterId, CreateSpotRequest req, string? ipAddress, CancellationToken ct = default);
    Task<IEnumerable<SpotResponse>> BulkCreateAsync(Guid requesterId, BulkCreateSpotRequest req, string? ipAddress, CancellationToken ct = default);
    Task<SpotResponse> GetByIdAsync(Guid spotId, CancellationToken ct = default);
    Task<IEnumerable<SpotResponse>> GetByLotIdAsync(Guid lotId, CancellationToken ct = default);
    Task<IEnumerable<SpotResponse>> GetAvailableAsync(
        Guid         lotId,
        SpotType?    spotType,
        VehicleType? vehicleType,
        bool?        isEV,
        bool?        isHandicapped,
        CancellationToken ct = default);
    Task<int> GetAvailableCountAsync(Guid lotId, CancellationToken ct = default);
    Task<SpotResponse> UpdateAsync(Guid spotId, Guid requesterId, bool isAdmin, UpdateSpotRequest req, string? ipAddress, CancellationToken ct = default);
    Task<SpotResponse> UpdatePriceAsync(Guid spotId, Guid requesterId, bool isAdmin, decimal pricePerHour, string? ipAddress, CancellationToken ct = default);
    Task DeleteAsync(Guid spotId, Guid requesterId, bool isAdmin, string? ipAddress, CancellationToken ct = default);
    /// <summary>Reserves a spot for a booking. Same booking again is an idempotent success; another holder fails (409).</summary>
    Task<SpotResponse> ReserveAsync(Guid spotId, Guid actorId, Guid? bookingId, string? ipAddress, CancellationToken ct = default);
    Task<SpotResponse> OccupyAsync(Guid spotId, Guid actorId, Guid? bookingId, string? ipAddress, CancellationToken ct = default);

    /// <summary>
    /// Guarded, idempotent release. Available: success, no change. A different holder: NotHeld, no change.
    /// This booking, no recorded holder (legacy row), or an empty <paramref name="bookingId"/> (admin/repair): freed.
    /// </summary>
    Task<SpotReleaseResult> ReleaseAsync(Guid spotId, Guid actorId, Guid? bookingId, string? ipAddress, CancellationToken ct = default);

    /// <summary>Counts the spots of a lot and tells ParkingLot the total and the free ones. Throws when it cannot be reached.</summary>
    Task SyncLotCountsAsync(Guid lotId, CancellationToken ct = default);
}
