// ─────────────────────────────────────────────────────────────────────────────
// MIRRORED CONTRACTS — kept in exact sync with
// ParkEase.Booking.Application/Sagas/SagaMessages.cs. BookingFulfillmentStateMachine
// declares Event<PaymentPaidEvent> / Event<PaymentFailedEvent> from this exact
// namespace; do NOT add fields here without changing both — any drift breaks the
// saga's exchange binding.
// ─────────────────────────────────────────────────────────────────────────────

namespace ParkEase.Booking.Application.Sagas;

/// <summary>The driver's payment was captured — the booking can be confirmed.</summary>
public sealed record PaymentPaidEvent(Guid BookingId, string RazorpayPaymentId);

public sealed record PaymentFailedEvent(Guid BookingId, string Reason);
