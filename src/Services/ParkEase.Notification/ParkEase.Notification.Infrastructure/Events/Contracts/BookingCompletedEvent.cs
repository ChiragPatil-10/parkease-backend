namespace ParkEase.Booking.Domain.Events
{
    public sealed record BookingCompletedEvent(
        Guid     BookingId,
        DateTime CheckedOutAt,
        decimal  FinalAmount,
        DateTime OccurredAt);
}
