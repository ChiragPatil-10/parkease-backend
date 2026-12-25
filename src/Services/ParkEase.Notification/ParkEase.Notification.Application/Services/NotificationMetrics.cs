using System.Diagnostics.Metrics;

namespace ParkEase.Notification.Application.Services;

/// <summary>Collected by ServiceTelemetry (every meter named ParkEase.*).</summary>
public static class NotificationMetrics
{
    private static readonly Meter Meter = new("ParkEase.Notification");

    /// <summary>Notifications given up on; each one has a Failed row in the notification log.</summary>
    public static readonly Counter<long> Failed = Meter.CreateCounter<long>("parkease.notification.failed");
}
