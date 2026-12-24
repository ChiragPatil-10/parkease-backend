namespace ParkEase.ParkingLot.Application.Exceptions;

/// <summary>Another service that must answer first cannot be reached: HTTP 503. The message is safe to show to users.</summary>
public sealed class ServiceUnavailableException : Exception
{
    public ServiceUnavailableException(string message, Exception inner) : base(message, inner) { }
}
