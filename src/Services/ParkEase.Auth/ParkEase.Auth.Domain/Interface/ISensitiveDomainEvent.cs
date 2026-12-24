namespace ParkEase.Auth.Domain.Interface;

/// <summary>
/// Marks an event whose payload carries a secret (for example a one-time token). The event
/// publisher never logs the payload of such an event, only its type.
/// </summary>
public interface ISensitiveDomainEvent : IDomainEvent
{
}
