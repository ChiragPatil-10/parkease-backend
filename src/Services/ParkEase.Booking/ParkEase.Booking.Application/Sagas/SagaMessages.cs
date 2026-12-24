using ParkEase.Booking.Domain.Enums;

namespace ParkEase.Booking.Application.Sagas;

// ── Commands (sent to start/drive the saga) ──────────────────────────────────

public sealed record CreateBookingCommand(
    Guid        BookingId,
    Guid        DriverId,
    Guid        LotId,
    Guid        SpotId,
    Guid        VehicleId,
    VehicleType VehicleType,
    DateTime    StartTime,
    decimal     TotalAmount);

public sealed record CheckOutBookingCommand(Guid BookingId, decimal FinalAmount);

// Code is optional so messages already queued (without it) still deserialize; null is treated as Other.
public sealed record CancelBookingCommand(Guid BookingId, string Reason, CancellationReason? Code = null);

/// <summary>The driver never checked in and the paid hours are over. Ends the booking without a refund.</summary>
public sealed record MarkNoShowCommand(Guid BookingId);

// ── Events (published internally by the saga / downstream HTTP-client steps) ─

public sealed record SpotReservedEvent(Guid BookingId, Guid SpotId, Guid LotId);

public sealed record SpotReservationFailedEvent(Guid BookingId, string Reason);

/// <summary>The driver's payment was captured (published by Payment after verify or the webhook).</summary>
public sealed record PaymentPaidEvent(Guid BookingId, string RazorpayPaymentId);

public sealed record PaymentFailedEvent(Guid BookingId, string Reason);
