namespace ParkEase.ParkingLot.Domain.Events
{
    public sealed record LotRejectedEvent(
        Guid     LotId,
        Guid     ManagerId,
        string   LotName,
        string?  Feedback,
        DateTime OccurredAt);
}
