namespace ParkEase.Payment.Application.Interfaces;

/// <summary>
/// Deliberately unconstrained (unlike Booking's IEventPublisher, which constrains
/// to IDomainEvent): this service publishes both its own Payment.Domain.Events
/// (which do implement IDomainEvent) AND mirrored saga messages —
/// ParkEase.Booking.Application.Sagas.PaymentHeldEvent / PaymentFailedEvent — which
/// are plain records with no shared interface, per §0's "do not edit Booking's
/// SagaMessages.cs" constraint.
/// </summary>
public interface IEventPublisher
{
    Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class;
}
