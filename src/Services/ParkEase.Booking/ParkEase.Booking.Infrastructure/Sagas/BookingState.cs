using MassTransit;

namespace ParkEase.Booking.Infrastructure.Sagas;

/// <summary>
/// The saga instance (BookingFulfillmentStateMachine's persisted state) — separate
/// from BookingEntity, the aggregate. CorrelationId == BookingId.
/// </summary>
public class BookingState : SagaStateMachineInstance
{
    public Guid    CorrelationId { get; set; }
    public string? CurrentState { get; set; }    
    public Guid    DriverId      { get; set; }
    public Guid    SpotId        { get; set; }
    public Guid    LotId         { get; set; }
    public decimal Amount        { get; set; }
    public uint    XMin          { get; set; } // optimistic concurrency, PostgreSQL xmin
}
