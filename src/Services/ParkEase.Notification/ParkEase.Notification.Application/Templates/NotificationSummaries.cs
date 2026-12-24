using System.Globalization;

namespace ParkEase.Notification.Application.Templates;

/// <summary>
/// Driver-safe, display-ready, plain-text summaries (no HTML) shown in the in-app
/// notifications list. Pure and side-effect free.
///
/// Safety rule: nothing here ever echoes free text from an event (cancel reasons, provider
/// or exception messages). Only a fixed set of known values is mapped to fixed sentences.
/// </summary>
public static class NotificationSummaries
{
    public const int MaxTitleLength   = 120;
    public const int MaxMessageLength = 300;

    // Template-data keys shared with the consumers.
    public const string LotNameKey      = "LotName";
    public const string SpotNumberKey   = "SpotNumber";
    public const string AmountPlainKey  = "AmountPlain";
    public const string CancelReasonKey = "CancelReason";
    public const string CancelReasonCodeKey = "CancelReasonCode";
    public const string CancelReasonTextKey = "CancelReasonText";

    private const string LegacyPaymentTimeoutSentence = "Payment was not received in time.";

    private static readonly IReadOnlyDictionary<string, string> Empty = new Dictionary<string, string>();

    /// <summary>Summary for an event with all the context that is available.</summary>
    public static (string Title, string? Message) Build(string eventType, IReadOnlyDictionary<string, string>? data)
    {
        data ??= Empty;
        var (title, message) = BuildCore(eventType, data);
        return (Truncate(title, MaxTitleLength)!, Truncate(message, MaxMessageLength));
    }

    /// <summary>The generic version, with no lot, spot, amount or reason.</summary>
    public static (string Title, string? Message) Fallback(string eventType) => Build(eventType, Empty);

    private static (string Title, string? Message) BuildCore(string eventType, IReadOnlyDictionary<string, string> data)
    {
        var context = ContextText(data);
        var money   = Money(data);
        var at      = context is null ? "" : $" at {context}";

        switch (eventType)
        {
            case EmailTemplates.BookingCreated:
                return ("Booking created", context is null
                    ? "Complete payment to confirm your booking."
                    : $"Complete payment to confirm your booking at {context}.");

            case EmailTemplates.BookingConfirmed:
                return ("Booking confirmed", context is null
                    ? "Your parking spot is reserved."
                    : $"{context}.");

            case EmailTemplates.BookingCancelled:
            {
                var reason = CancelReasonText(
                    data.TryGetValue(CancelReasonCodeKey, out var code) ? code : null,
                    data.TryGetValue(CancelReasonKey, out var r) ? r : null);
                return ("Booking cancelled", context is null ? reason : $"{context}. {reason}");
            }

            case EmailTemplates.BookingCompleted:
                return ("Checked out", money is null
                    ? (context is null ? "Your stay is complete." : $"Your stay at {context} is complete.")
                    : $"Total charged {money}{at}");

            case EmailTemplates.BookingNoShow:
                return ("Reservation missed", context is null
                    ? "The spot was released."
                    : $"{context}. The spot was released.");

            case EmailTemplates.PaymentCaptured:
                return ("Payment received", money is null
                    ? $"Your payment for your booking{at} was received."
                    : $"{money} paid for your booking{at}.");

            case EmailTemplates.PaymentRefunded:
                return ("Refund processed", money is null
                    ? $"A refund was processed for your booking{at}."
                    : $"{money} refunded for your booking{at}.");

            case EmailTemplates.VehicleDeactivated:
                return ("Vehicle removed", "A vehicle was removed from your account.");
            case EmailTemplates.LotApproved:
                return ("Parking lot approved", "Your parking lot was approved. Open it from My Lots when you are ready for bookings.");
            case EmailTemplates.LotRejected:
                return ("Parking lot not approved", "Your parking lot was not approved. Open My Lots to see the feedback.");
            case EmailTemplates.ManagerApplicationApproved:
                return ("Application approved", "Your manager application was approved.");
            case EmailTemplates.ManagerApplicationRejected:
                return ("Application update", "Your manager application was not approved. See your email for the admin's feedback.");
            case EmailTemplates.UserSuspended:
                return ("Account suspended", "Your account was suspended. Contact support if you think this is a mistake.");
            case EmailTemplates.UserReactivated:
                return ("Account reactivated", "Your account is active again.");
            case EmailTemplates.PasswordChanged:
                return ("Password changed", "Your password was changed.");
            case EmailTemplates.PasswordResetRequested:
                return ("Password reset requested", "A password reset link was sent to your email.");
            case EmailTemplates.UserRegistered:
                return ("Welcome to ParkEase", "Your account was created.");

            default:
                return ("Notification", null);
        }
    }

    /// <summary>
    /// Maps a cancel reason ONLY from known values; everything else (including "Other" and any
    /// free text such as driver notes or provider errors) gets the generic sentence.
    /// </summary>
    public static string CancelReasonText(string? code, string? legacyReason)
    {
        // The code (Booking's stored CancellationReason) wins. Only events published before
        // the code existed fall back to the legacy sentence; free text is never echoed.
        var value = string.IsNullOrWhiteSpace(code) ? (legacyReason?.Trim() ?? string.Empty) : code.Trim();

        if (value.Equals("PaymentTimeout", StringComparison.OrdinalIgnoreCase) ||
            (string.IsNullOrWhiteSpace(code) &&
             value.Equals(LegacyPaymentTimeoutSentence, StringComparison.OrdinalIgnoreCase)))
            return "The payment window expired.";
        if (value.Equals("DriverCancelled", StringComparison.OrdinalIgnoreCase))
            return "You cancelled this booking.";
        if (value.Equals("PaymentFailed", StringComparison.OrdinalIgnoreCase))
            return "Payment could not be completed.";
        if (value.Equals("SpotUnavailable", StringComparison.OrdinalIgnoreCase))
            return "The spot was no longer available.";

        return "The booking was cancelled.";
    }

    internal static string? ContextText(IReadOnlyDictionary<string, string> data)
    {
        var lot  = Clean(data, LotNameKey);
        var spot = Clean(data, SpotNumberKey);

        if (lot is not null && spot is not null) return $"{lot}, spot {spot}";
        if (lot is not null)                     return lot;
        if (spot is not null)                    return $"Spot {spot}";
        return null;
    }

    /// <summary>"₹120" for whole numbers, "₹120.50" otherwise; null when there is no usable amount.</summary>
    internal static string? Money(IReadOnlyDictionary<string, string> data)
    {
        var raw = Clean(data, AmountPlainKey);
        if (raw is null ||
            !decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
            return null;

        var formatted = amount == decimal.Truncate(amount)
            ? amount.ToString("0", CultureInfo.InvariantCulture)
            : amount.ToString("0.00", CultureInfo.InvariantCulture);
        return "₹" + formatted;
    }

    private static string? Clean(IReadOnlyDictionary<string, string> data, string key)
        => data.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

    private static string? Truncate(string? value, int max)
    {
        if (value is null || value.Length <= max) return value;
        var cut = max;
        if (char.IsHighSurrogate(value[cut - 1])) cut--; // do not split a surrogate pair
        return value[..cut];
    }
}
