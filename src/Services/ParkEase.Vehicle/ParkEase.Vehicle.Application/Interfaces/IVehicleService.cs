using ParkEase.Vehicle.Application.DTOs;

namespace ParkEase.Vehicle.Application.Interfaces;

public interface IVehicleService
{
    Task<VehicleResponse> CreateAsync(Guid driverId, CreateVehicleRequest req, CancellationToken ct = default);
    Task<IEnumerable<VehicleResponse>> GetByDriverAsync(Guid driverId, CancellationToken ct = default);
    Task<VehicleResponse> GetByIdAsync(Guid vehicleId, Guid requesterId, bool isInternal, CancellationToken ct = default);
    Task<VehicleValidationResponse> ValidateAsync(Guid vehicleId, CancellationToken ct = default);

    /// <summary>
    /// Deletes a vehicle. Throws InvalidOperationException (409) while the vehicle has an active
    /// (Pending/Confirmed/CheckedIn) booking, and ServiceUnavailableException (503) when Booking cannot be asked.
    /// </summary>
    Task DeleteAsync(Guid vehicleId, Guid driverId, CancellationToken ct = default);
}
