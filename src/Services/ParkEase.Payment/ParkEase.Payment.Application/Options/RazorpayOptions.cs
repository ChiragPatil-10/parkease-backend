namespace ParkEase.Payment.Application.Options;

/// <summary>Bound from the "Razorpay" configuration section (secrets come from user-secrets / environment).</summary>
public sealed class RazorpayOptions
{
    public const string SectionName = "Razorpay";

    /// <summary>Public key id — safe to show to the frontend (it opens Razorpay Checkout).</summary>
    public string KeyId { get; set; } = string.Empty;

    /// <summary>Signs and verifies payment signatures and authenticates API calls. Never exposed.</summary>
    public string KeySecret { get; set; } = string.Empty;

    /// <summary>The secret configured on the Razorpay webhook. Blank = the webhook endpoint answers 503.</summary>
    public string WebhookSecret { get; set; } = string.Empty;
}
