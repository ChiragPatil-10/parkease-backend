namespace ParkEase.Auth.Application.DTOs;

/// <summary>Optional body of reject-manager. Feedback is trimmed, empty becomes null, max 500 characters.</summary>
public sealed record RejectManagerRequest(string? Feedback = null);
