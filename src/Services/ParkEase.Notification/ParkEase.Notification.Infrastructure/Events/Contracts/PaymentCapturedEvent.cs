namespace ParkEase.Payment.Domain.Events
{
    public sealed record PaymentCapturedEvent(
        Guid     PaymentId,
        Guid     BookingId,
        decimal  Amount,
        string   GatewayOrderId,
        DateTime OccurredAt);
}
