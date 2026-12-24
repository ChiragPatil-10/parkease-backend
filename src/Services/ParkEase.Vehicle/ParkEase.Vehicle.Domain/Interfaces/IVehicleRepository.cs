using ParkEase.Vehicle.Domain.Entities;

namespace ParkEase.Vehicle.Domain.Interfaces;

public interface IVehicleRepository
{
    Task<VehicleEntity?> GetByIdAsync(Guid vehicleId, CancellationToken ct = default);
    Task<IEnumerable<VehicleEntity>> GetByDriverIdAsync(Guid driverId, CancellationToken ct = default);
    Task<bool> ExistsByPlateNumberAsync(string plateNumber, CancellationToken ct = default);
    Task AddAsync(VehicleEntity vehicle, CancellationToken ct = default);
    Task UpdateAsync(VehicleEntity vehicle, CancellationToken ct = default);
    Task DeleteAsync(VehicleEntity vehicle, CancellationToken ct = default);
}
