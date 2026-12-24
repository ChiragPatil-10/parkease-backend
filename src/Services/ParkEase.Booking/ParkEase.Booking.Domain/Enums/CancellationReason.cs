namespace ParkEase.Booking.Domain.Enums;

/// <summary>Why a booking was cancelled. Stored as the enum name; the free-text reason is not stored.</summary>
public enum CancellationReason { DriverCancelled, PaymentTimeout, PaymentFailed, SpotUnavailable, Other }
