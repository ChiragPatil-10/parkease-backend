namespace ParkEase.Payment.Domain.Events;

/// <summary>
/// Audit-only event — published for observability when a held payment is captured
/// on booking completion. Nothing currently consumes this; the Booking saga does
/// NOT wait on it (see BookingFulfillmentStateMachine, which already finalizes at
/// Completed without a capture-confirmation step).
/// </summary>
public sealed record PaymentCapturedEvent(
    Guid     PaymentId,
    Guid     BookingId,
    decimal  Amount,
    string   GatewayOrderId,
    DateTime OccurredAt) : IDomainEvent;
