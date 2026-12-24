namespace ParkEase.ParkingLot.Domain.Events
{
    public sealed record LotApprovedEvent(
        Guid     LotId,
        Guid     ManagerId,
        string   LotName,
        DateTime OccurredAt);
}
