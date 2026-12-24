namespace ParkEase.ParkingLot.Application.DTOs;

/// <summary>Feedback is trimmed, empty becomes null, and more than 500 characters is a 400.</summary>
public sealed record RejectLotRequest(string? Feedback = null);
