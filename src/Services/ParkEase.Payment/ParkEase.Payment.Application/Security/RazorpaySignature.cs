using System.Security.Cryptography;
using System.Text;

namespace ParkEase.Payment.Application.Security;

/// <summary>HMAC-SHA256 signatures as Razorpay defines them, compared in constant time.</summary>
public static class RazorpaySignature
{
    /// <summary>Lower-case hex HMAC-SHA256 of <paramref name="payload"/>.</summary>
    public static string ComputeHex(string secret, byte[] payload)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(hmac.ComputeHash(payload)).ToLowerInvariant();
    }

    public static string ComputeHex(string secret, string payload) =>
        ComputeHex(secret, Encoding.UTF8.GetBytes(payload));

    /// <summary>Checkout signature: HMAC(key_secret, "{order_id}|{payment_id}").</summary>
    public static bool IsValidPaymentSignature(
        string keySecret, string orderId, string paymentId, string? signature) =>
        IsMatch(ComputeHex(keySecret, $"{orderId}|{paymentId}"), signature);

    /// <summary>Webhook signature: HMAC(webhook_secret, raw request body) from X-Razorpay-Signature.</summary>
    public static bool IsValidWebhookSignature(string webhookSecret, byte[] rawBody, string? signature) =>
        IsMatch(ComputeHex(webhookSecret, rawBody), signature);

    private static bool IsMatch(string expectedHex, string? provided)
    {
        if (string.IsNullOrWhiteSpace(provided))
            return false;

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expectedHex),
            Encoding.ASCII.GetBytes(provided.Trim().ToLowerInvariant()));
    }
}
