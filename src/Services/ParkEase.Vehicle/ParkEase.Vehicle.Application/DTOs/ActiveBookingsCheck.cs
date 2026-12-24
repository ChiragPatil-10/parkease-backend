namespace ParkEase.Vehicle.Application.DTOs;

/// <summary>
/// Result of checking whether a vehicle has any non-terminal (Pending/Confirmed)
/// bookings. Returned by IBookingServiceClient — stubbed until Booking Service exists.
/// </summary>
public sealed record ActiveBookingsCheck(
    bool   HasActiveBookings,
    int    ActiveBookingCount);
