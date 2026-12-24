using ParkEase.Spot.Domain.Entities;
using ParkEase.Spot.Domain.Enums;

namespace ParkEase.Spot.Domain.Interfaces;

public interface ISpotRepository
{
    Task<ParkingSpot?> GetByIdAsync(Guid spotId, CancellationToken ct = default);
    Task<IEnumerable<ParkingSpot>> GetByLotIdAsync(Guid lotId, CancellationToken ct = default);
    Task<IEnumerable<ParkingSpot>> GetAvailableAsync(
        Guid         lotId,
        SpotType?    spotType,
        VehicleType? vehicleType,
        bool?        isEV,
        bool?        isHandicapped,
        CancellationToken ct = default);
    Task<int> GetAvailableCountAsync(Guid lotId, CancellationToken ct = default);
    Task AddAsync(ParkingSpot spot, CancellationToken ct = default);
    Task AddRangeAsync(IEnumerable<ParkingSpot> spots, CancellationToken ct = default);
    Task UpdateAsync(ParkingSpot spot, CancellationToken ct = default);
    Task DeleteAsync(ParkingSpot spot, CancellationToken ct = default);
}
