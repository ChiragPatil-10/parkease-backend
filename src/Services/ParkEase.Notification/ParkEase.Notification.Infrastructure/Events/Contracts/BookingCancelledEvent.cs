namespace ParkEase.Booking.Domain.Events
{
    public sealed record BookingCancelledEvent(
        Guid     BookingId,
        string   CancelReason,
        DateTime OccurredAt,
        string?  CancelReasonCode = null,
        Guid?    DriverId         = null,
        string?  LotName          = null,
        string?  SpotNumber       = null,
        decimal? TotalAmount      = null);
}
