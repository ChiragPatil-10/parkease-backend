namespace ParkEase.Booking.Domain.Events
{
    public sealed record BookingCreatedEvent(
        Guid                                      BookingId,
        Guid                                      DriverId,
        Guid                                      LotId,
        Guid                                      SpotId,
        ParkEase.Booking.Domain.Enums.VehicleType VehicleType,
        decimal                                   TotalAmount,
        DateTime                                  OccurredAt,
        string?                                   LotName    = null,
        string?                                   SpotNumber = null);
}
