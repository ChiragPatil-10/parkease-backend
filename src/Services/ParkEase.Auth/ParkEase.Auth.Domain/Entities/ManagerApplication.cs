using ParkEase.Auth.Domain.Enums;

namespace ParkEase.Auth.Domain.Entities;

public class ManagerApplication
{
    public Guid   ApplicationId  { get; private set; }
    public Guid   UserId         { get; private set; }
    public string FullName       { get; private set; } = string.Empty;
    public string Email          { get; private set; } = string.Empty;
    public string Phone          { get; private set; } = string.Empty;
    public string BusinessName   { get; private set; } = string.Empty;
    public string ParkingAddress { get; private set; } = string.Empty;
    public ApplicationStatus Status { get; private set; } = ApplicationStatus.Pending;
    /// <summary>The admin's note when the application was rejected; null when none was given.</summary>
    public string? Feedback      { get; private set; }
    public DateTime CreatedAt    { get; private set; }
    public DateTime UpdatedAt    { get; private set; }

    // Navigation
    public User User { get; private set; } = null!;

    private ManagerApplication() { }

    public static ManagerApplication Create(
        Guid   userId,
        string fullName,
        string email,
        string phone,
        string businessName,
        string parkingAddress)
    {
        if (string.IsNullOrWhiteSpace(businessName))
            throw new ArgumentException("Business name is required.");

        if (string.IsNullOrWhiteSpace(parkingAddress))
            throw new ArgumentException("Parking address is required.");

        var now = DateTime.UtcNow;
        return new ManagerApplication
        {
            ApplicationId  = Guid.NewGuid(),
            UserId         = userId,
            FullName       = fullName.Trim(),
            Email          = email.Trim().ToLowerInvariant(),
            Phone          = phone.Trim(),
            BusinessName   = businessName.Trim(),
            ParkingAddress = parkingAddress.Trim(),
            Status         = ApplicationStatus.Pending,
            CreatedAt      = now,
            UpdatedAt      = now
        };
    }

    public void Approve()
    {
        if (Status != ApplicationStatus.Pending)
            throw new InvalidOperationException($"Cannot approve an application with status '{Status}'.");

        Status    = ApplicationStatus.Approved;
        UpdatedAt = DateTime.UtcNow;
    }

    public const int MaxFeedbackLength = 500;

    /// <summary>Trims the text; empty or whitespace becomes null; over 500 characters is an ArgumentException (400).</summary>
    public static string? NormalizeFeedback(string? feedback)
    {
        var trimmed = feedback?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return null;
        if (trimmed.Length > MaxFeedbackLength)
            throw new ArgumentException($"Feedback must not exceed {MaxFeedbackLength} characters.");
        return trimmed;
    }

    public void Reject(string? feedback = null)
    {
        if (Status != ApplicationStatus.Pending)
            throw new InvalidOperationException($"Cannot reject an application with status '{Status}'.");

        var normalized = NormalizeFeedback(feedback);

        Status    = ApplicationStatus.Rejected;
        Feedback  = normalized;
        UpdatedAt = DateTime.UtcNow;
    }
}