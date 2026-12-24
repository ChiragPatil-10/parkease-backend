namespace ParkEase.Payment.Domain.Events
{
    public sealed record PaymentRefundedEvent(
        Guid     PaymentId,
        Guid     BookingId,
        decimal  Amount,
        string   GatewayOrderId,
        DateTime OccurredAt);
}
