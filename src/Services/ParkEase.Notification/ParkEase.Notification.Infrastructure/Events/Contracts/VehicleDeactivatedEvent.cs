namespace ParkEase.Vehicle.Domain.Events
{
    public sealed record VehicleDeactivatedEvent(
        Guid     VehicleId,
        Guid     DriverId,
        string   PlateNumber,
        DateTime DeactivatedAt,
        DateTime OccurredAt);
}
