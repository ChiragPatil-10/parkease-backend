namespace ParkEase.Booking.Domain.Exceptions;

/// <summary>A booking with this idempotency key is already stored, by this driver or by another one.</summary>
public sealed class DuplicateIdempotencyKeyException : Exception
{
    public DuplicateIdempotencyKeyException(Exception inner)
        : base("A booking with this idempotency key already exists.", inner)
    {
    }
}
