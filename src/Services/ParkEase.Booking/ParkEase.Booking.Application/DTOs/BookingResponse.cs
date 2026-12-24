namespace ParkEase.Booking.Application.DTOs;

public sealed record BookingResponse(
    Guid      BookingId,
    Guid      DriverId,
    Guid      LotId,
    Guid      SpotId,
    Guid      VehicleId,
    string    VehicleType,
    DateTime  StartTime,
    DateTime? EndTime,
    decimal   TotalAmount,
    string    Status,
    DateTime  CreatedAt,
    DateTime  UpdatedAt,
    // While the booking is Pending: when it is cancelled if still unpaid. Null otherwise.
    DateTime? PaymentDueAt = null,
    // Snapshot taken at creation; null for older bookings or when unavailable.
    string?   LotName     = null,
    string?   SpotNumber  = null,
    string?   SpotType    = null,
    string?   PlateNumber = null,
    // CancellationReason enum name, only when Status is Cancelled; otherwise null.
    string?   CancelReason = null,
    // End of the paid hours. A booking not checked in by then becomes a NoShow. Null for older bookings.
    DateTime? PaidUntil    = null);
