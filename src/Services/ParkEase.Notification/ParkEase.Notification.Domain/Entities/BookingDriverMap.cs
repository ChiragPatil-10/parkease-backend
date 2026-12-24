namespace ParkEase.Notification.Domain.Entities;

/// <summary>
/// NOT in the original spec — added because ParkEase.Booking.Domain.Events.BookingConfirmedEvent,
/// BookingCancelledEvent, BookingCompletedEvent, and BookingNoShowEvent (and Payment's
/// PaymentCapturedEvent/PaymentRefundedEvent) carry only BookingId, not DriverId. Since
/// this service must resolve a DriverId -> email and has no synchronous dependency on
/// Booking Service, it maintains this tiny local read-through cache, populated the moment
/// BookingCreatedEvent (which DOES carry DriverId) is first consumed. If a lifecycle event
/// arrives for a BookingId this service never saw BookingCreatedEvent for (e.g. service was
/// down at creation time), the consumer logs a warning and skips — it never crashes.
///
/// It also caches display context (lot name, spot number, total amount) so notification
/// summaries can say where the booking is. These are null for rows written before the
/// context columns existed, or when the booking had no snapshot.
/// </summary>
public sealed class BookingDriverMap
{
    public Guid     BookingId   { get; private set; }
    public Guid     DriverId    { get; private set; }
    public DateTime CreatedAt   { get; private set; }
    public string?  LotName     { get; private set; }
    public string?  SpotNumber  { get; private set; }
    public decimal? TotalAmount { get; private set; }

    private BookingDriverMap() { }

    public static BookingDriverMap Create(
        Guid bookingId, Guid driverId,
        string? lotName = null, string? spotNumber = null, decimal? totalAmount = null)
    {
        return new BookingDriverMap
        {
            BookingId   = bookingId,
            DriverId    = driverId,
            CreatedAt   = DateTime.UtcNow,
            LotName     = Truncate(lotName, 200),
            SpotNumber  = Truncate(spotNumber, 20),
            TotalAmount = totalAmount
        };
    }

    private static string? Truncate(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        value = value.Trim();
        return value.Length <= max ? value : value[..max];
    }
}
