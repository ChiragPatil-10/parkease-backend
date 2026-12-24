namespace ParkEase.Booking.Application.DTOs;

/// <summary>The reason is optional.</summary>
public sealed record CancelBookingRequest(string? Reason = null);
