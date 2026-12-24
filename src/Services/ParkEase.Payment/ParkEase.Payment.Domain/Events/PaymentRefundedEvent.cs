namespace ParkEase.Payment.Domain.Events;

/// <summary>
/// Audit-only event — published for observability if a previously captured payment
/// is refunded following a (currently unreachable, but handled for correctness)
/// post-completion cancellation.
/// </summary>
public sealed record PaymentRefundedEvent(
    Guid     PaymentId,
    Guid     BookingId,
    decimal  Amount,
    string   GatewayOrderId,
    DateTime OccurredAt) : IDomainEvent;
