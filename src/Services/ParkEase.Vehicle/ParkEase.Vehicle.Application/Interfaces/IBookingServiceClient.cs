using ParkEase.Vehicle.Application.DTOs;

namespace ParkEase.Vehicle.Application.Interfaces;

/// <summary>
/// Client for Booking Service. Backed by BookingServiceClient
/// (Infrastructure/HttpClients/BookingServiceClient), an HTTP client calling Booking
/// Service's GET /internal/bookings/vehicle/{vehicleId}/active-count endpoint.
/// </summary>
public interface IBookingServiceClient
{
    Task<ActiveBookingsCheck> CheckActiveBookingsAsync(Guid vehicleId, CancellationToken ct = default);
}
