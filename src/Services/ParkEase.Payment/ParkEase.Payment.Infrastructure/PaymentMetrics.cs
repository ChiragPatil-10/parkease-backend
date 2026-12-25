using System.Diagnostics.Metrics;

namespace ParkEase.Payment.Infrastructure;

/// <summary>Collected by ServiceTelemetry (every meter named ParkEase.*).</summary>
public static class PaymentMetrics
{
    private static readonly Meter Meter = new("ParkEase.Payment");

    /// <summary>Each one is a customer waiting for money and needs a manual refund. Alert on any increase.</summary>
    public static readonly Counter<long> RefundsFailed = Meter.CreateCounter<long>("parkease.payment.refunds_failed");

    /// <summary>Bookings that were cancelled because no Razorpay order could be made.</summary>
    public static readonly Counter<long> OrdersFailed = Meter.CreateCounter<long>("parkease.payment.orders_failed");
}
