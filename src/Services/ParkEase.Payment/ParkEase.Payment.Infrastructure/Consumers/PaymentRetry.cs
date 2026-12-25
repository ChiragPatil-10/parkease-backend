namespace ParkEase.Payment.Infrastructure.Consumers;

public static class PaymentRetry
{
    /// <summary>Waits between the deliveries of one message. Bounded on purpose: the driver is waiting for the order.</summary>
    public static readonly TimeSpan[] Intervals =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10)];
}
