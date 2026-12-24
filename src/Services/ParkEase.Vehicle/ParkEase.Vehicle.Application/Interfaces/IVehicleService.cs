using ParkEase.Vehicle.Application.DTOs;

namespace ParkEase.Vehicle.Application.Interfaces;

public interface IVehicleService
{
    Task<VehicleResponse> CreateAsync(Guid driverId, CreateVehicleRequest req, CancellationToken ct = default);
    Task<IEnumerable<VehicleResponse>> GetByDriverAsync(Guid driverId, CancellationToken ct = default);
    Task<VehicleResponse> GetByIdAsync(Guid vehicleId, Guid requesterId, bool isInternal, CancellationToken ct = default);
    Task<VehicleValidationResponse> ValidateAsync(Guid vehicleId, CancellationToken ct = default);

    /// <summary>
    /// Deletes a vehicle. If the vehicle has active (Pending/Confirmed) bookings and
    /// <paramref name="confirm"/> is false, throws InvalidOperationException (mapped to
    /// 409 Conflict by the exception middleware) instead of deleting, so the caller can
    /// re-issue the request with confirm=true once the driver has acknowledged the warning.
    /// </summary>
    Task DeleteAsync(Guid vehicleId, Guid driverId, bool confirm, CancellationToken ct = default);
}
