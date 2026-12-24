namespace ParkEase.Booking.Domain.Exceptions;

/// <summary>The vehicle already has an active (Pending, Confirmed or CheckedIn) booking.</summary>
public sealed class VehicleAlreadyBookedException : Exception
{
    public VehicleAlreadyBookedException()
        : base("This vehicle already has an active booking. Finish or cancel that booking first.")
    {
    }
}
