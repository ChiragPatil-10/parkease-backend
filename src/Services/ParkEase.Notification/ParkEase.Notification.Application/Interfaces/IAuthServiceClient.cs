namespace ParkEase.Notification.Application.Interfaces;

public sealed record UserContactInfo(Guid UserId, string Email, string FullName);

/// <summary>
/// Resolves a DriverId/ManagerId into contact info via Auth Service's internal
/// (X-Internal-Key protected) endpoint — needed because Booking/Payment/Vehicle/
/// ParkingLot events only carry a user id, not an email. See BookingServiceClient
/// in ParkEase.Vehicle.Infrastructure.HttpClients for the pattern this mirrors.
/// </summary>
public interface IAuthServiceClient
{
    Task<UserContactInfo?> GetUserContactAsync(Guid userId, CancellationToken ct = default);
}
