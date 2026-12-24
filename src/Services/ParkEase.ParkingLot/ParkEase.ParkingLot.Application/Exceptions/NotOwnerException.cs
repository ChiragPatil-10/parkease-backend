namespace ParkEase.ParkingLot.Application.Exceptions;

/// <summary>
/// The caller is signed in but the item belongs to someone else: HTTP 403. Kept apart from
/// <see cref="UnauthorizedAccessException"/> (HTTP 401, "sign in again") so a client never ends a valid session.
/// </summary>
public sealed class NotOwnerException : Exception
{
    public NotOwnerException(string message) : base(message) { }
}
