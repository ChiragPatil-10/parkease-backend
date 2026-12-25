namespace ParkEase.Notification.Application.Services;

/// <summary>Whether the message being handled will be delivered again if this attempt fails. Set per message by DeliveryAttemptFilter.</summary>
public sealed class DeliveryAttempt
{
    public bool CanBeRetried { get; set; }
}
