using ParkEase.Booking.Application.DTOs;

namespace ParkEase.Booking.Application.Interfaces;

public interface IVehicleServiceClient
{
    Task<VehicleValidationDto?> ValidateAsync(Guid vehicleId, CancellationToken ct = default);
}
