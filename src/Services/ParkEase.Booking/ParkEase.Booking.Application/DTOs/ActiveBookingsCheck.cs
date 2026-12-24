namespace ParkEase.Booking.Application.DTOs;

/// <summary>
/// Returned by GET /internal/bookings/vehicle/{vehicleId}/active-count.
/// Shape mirrors Vehicle Service's ActiveBookingsCheck(HasActiveBookings, ActiveBookingCount)
/// so its BookingServiceClient can map directly.
/// </summary>
public sealed record ActiveBookingsCheck(
    bool HasActiveBookings,
    int  ActiveBookingCount);
