using System.Text.Json;
using Microsoft.Extensions.Logging;
using ParkEase.Payment.Application.Interfaces;
using ParkEase.Payment.Application.Options;
using ParkEase.Payment.Application.Security;
using ParkEase.Payment.Domain.Entities;

namespace ParkEase.Payment.Application.Services;

public enum WebhookResult
{
    /// <summary>No webhook secret is configured, so nothing can be trusted.</summary>
    NotConfigured,
    InvalidSignature,
    /// <summary>The event was valid but needs no action (other event types, unknown orders, mismatches).</summary>
    Ignored,
    Processed
}

/// <summary>
/// Handles Razorpay webhooks. The signature is checked against the exact request bytes
/// before anything in the body is read. Only "payment.captured" and "order.paid" act.
/// </summary>
public sealed class PaymentWebhookService
{
    private readonly IPaymentRepository        _repo;
    private readonly IPaymentSettlementService _settlement;
    private readonly RazorpayOptions           _razorpay;
    private readonly ILogger<PaymentWebhookService> _logger;

    public PaymentWebhookService(
        IPaymentRepository repo,
        IPaymentSettlementService settlement,
        RazorpayOptions razorpay,
        ILogger<PaymentWebhookService> logger)
    {
        _repo       = repo;
        _settlement = settlement;
        _razorpay   = razorpay;
        _logger     = logger;
    }

    public async Task<WebhookResult> HandleAsync(byte[] rawBody, string? signature, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_razorpay.WebhookSecret))
        {
            _logger.LogError("[WEBHOOK] Razorpay:WebhookSecret is not configured — rejecting webhook.");
            return WebhookResult.NotConfigured;
        }

        if (!RazorpaySignature.IsValidWebhookSignature(_razorpay.WebhookSecret, rawBody, signature))
        {
            _logger.LogWarning("[WEBHOOK] Rejected a webhook with an invalid signature.");
            return WebhookResult.InvalidSignature;
        }

        string? eventName;
        string? paymentId, orderId, status, currency;
        long    amount;
        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            var root = doc.RootElement;

            eventName = Str(root, "event");
            if (eventName is not ("payment.captured" or "order.paid"))
            {
                _logger.LogInformation("[WEBHOOK] Ignoring event {Event}.", eventName);
                return WebhookResult.Ignored;
            }

            if (!root.TryGetProperty("payload", out var payload) ||
                !payload.TryGetProperty("payment", out var paymentNode) ||
                !paymentNode.TryGetProperty("entity", out var entity))
            {
                _logger.LogWarning("[WEBHOOK] {Event} had no payment entity — ignoring.", eventName);
                return WebhookResult.Ignored;
            }

            paymentId = Str(entity, "id");
            orderId   = Str(entity, "order_id");
            status    = Str(entity, "status");
            currency  = Str(entity, "currency");
            amount    = entity.TryGetProperty("amount", out var a) && a.TryGetInt64(out var v) ? v : -1;
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "[WEBHOOK] Signed body was not valid JSON — ignoring.");
            return WebhookResult.Ignored;
        }

        if (string.IsNullOrWhiteSpace(paymentId) || string.IsNullOrWhiteSpace(orderId))
        {
            _logger.LogWarning("[WEBHOOK] {Event} was missing the payment or order id — ignoring.", eventName);
            return WebhookResult.Ignored;
        }

        var payment = await _repo.GetByGatewayOrderIdAsync(orderId, ct);
        if (payment is null)
        {
            _logger.LogInformation("[WEBHOOK] {Event} for unknown order {OrderId} — ignoring.", eventName, orderId);
            return WebhookResult.Ignored;
        }

        if (!string.Equals(status, "captured", StringComparison.OrdinalIgnoreCase) ||
            amount != payment.AmountInPaise ||
            !string.Equals(currency, PaymentEntity.CurrencyCode, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogError(
                "[WEBHOOK] {Event} for order {OrderId} does not match booking {BookingId} " +
                "(status {Status}, amount {Amount} vs {Expected}, currency {Currency}) — not confirming.",
                eventName, orderId, payment.BookingId, status, amount, payment.AmountInPaise, currency);
            return WebhookResult.Ignored;
        }

        // Exceptions (database, concurrency) propagate as a 500 so Razorpay retries; the call is idempotent.
        var outcome = await _settlement.ConfirmAsync(payment, paymentId, ct);

        _logger.LogInformation(
            "[WEBHOOK] {Event} for booking {BookingId} handled: {Result}", eventName, payment.BookingId, outcome.Result);

        return WebhookResult.Processed;
    }

    private static string? Str(JsonElement node, string name) =>
        node.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
}
