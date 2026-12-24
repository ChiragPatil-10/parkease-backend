namespace ParkEase.Booking.Application.DTOs;

/// <summary>
/// One row of the manager's "bookings of my lot" list. Deliberately minimal: it carries no driver,
/// vehicle, payment-deadline or idempotency data.
/// </summary>
public sealed record ManagerLotBookingResponse(
    Guid      BookingId,
    string?   SpotNumber,
    string?   PlateNumber,
    DateTime  StartTime,
    decimal   TotalAmount,
    string    Status,
    // CancellationReason code name, only when Status is Cancelled; never free text.
    string?   CancelReason);
