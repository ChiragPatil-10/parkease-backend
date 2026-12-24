using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;

namespace ParkEase.Auth.Application.Services;

/// <summary>
/// The admin-facing status of a user. IsActive alone cannot tell a suspended user from a
/// manager still waiting for approval, so inactive managers also look at their latest
/// manager application.
/// </summary>
public static class UserStatuses
{
    public const string Active          = "Active";
    public const string PendingApproval = "PendingApproval";
    public const string Rejected        = "Rejected";
    public const string Suspended       = "Suspended";

    /// <summary>True when the status depends on the user's manager application.</summary>
    public static bool NeedsApplication(User user)
        => !user.IsActive && user.Role == UserRole.Manager;

    public static string For(User user, ApplicationStatus? latestApplication)
    {
        if (user.IsActive)
            return Active;

        if (user.Role == UserRole.Manager)
        {
            if (latestApplication == ApplicationStatus.Pending)  return PendingApproval;
            if (latestApplication == ApplicationStatus.Rejected) return Rejected;
        }

        return Suspended;
    }
}
