using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ParkEase.Payment.Application.Interfaces;

namespace ParkEase.Payment.Infrastructure.Gateway;

/// <summary>
/// Real Razorpay Orders API client — POST https://api.razorpay.com/v1/orders with
/// Basic Auth (test key_id/key_secret). This is a genuine test-mode HTTP call and
/// will show up in the Razorpay test dashboard (see §0). We do NOT call the
/// Payments/Refunds APIs — those need a real payment_id that only exists after an
/// actual checkout, and ParkEase's booking flow has no checkout UI.
/// </summary>
public sealed class RazorpayOrderClient : IPaymentGatewayClient
{
    private readonly HttpClient                     _http;
    private readonly ILogger<RazorpayOrderClient>   _logger;
    private readonly string                         _keyId;
    private readonly string                         _keySecret;

    public RazorpayOrderClient(
        HttpClient http,
        IConfiguration config,
        ILogger<RazorpayOrderClient> logger)
    {
        _http      = http;
        _logger    = logger;
        _keyId     = config["Razorpay:KeyId"]
            ?? throw new InvalidOperationException("Razorpay:KeyId is missing.");
        _keySecret = config["Razorpay:KeySecret"]
            ?? throw new InvalidOperationException("Razorpay:KeySecret is missing.");
    }

    public async Task<string> CreateOrderAsync(Guid bookingId, decimal amount, CancellationToken ct = default)
    {
        // Razorpay amounts are in the smallest currency unit — paise, not rupees.
        var amountInPaise = (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);

        var requestBody = new RazorpayOrderRequest(
            Amount:   amountInPaise,
            Currency: "INR",
            Receipt:  bookingId.ToString());

        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/orders")
        {
            Content = JsonContent.Create(requestBody)
        };
        var raw = await SendAsync(request, $"create the order for booking {bookingId}", ct);

        RazorpayOrderResponse? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<RazorpayOrderResponse>(raw);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "[RAZORPAY] Malformed response for booking {BookingId}: {Body}", bookingId, raw);
            throw new PaymentGatewayException("Razorpay returned a malformed order response.", ex);
        }

        if (parsed is null || string.IsNullOrWhiteSpace(parsed.Id))
            throw new PaymentGatewayException("Razorpay order response did not contain an order id.");

        _logger.LogInformation(
            "[RAZORPAY] Order {OrderId} created for booking {BookingId} ({AmountPaise} paise)",
            parsed.Id, bookingId, amountInPaise);

        return parsed.Id;
    }

    public async Task<GatewayPayment> GetPaymentAsync(string razorpayPaymentId, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"v1/payments/{Uri.EscapeDataString(razorpayPaymentId)}");
        var raw = await SendAsync(request, "fetch payment", ct);

        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;

            var id       = root.TryGetProperty("id", out var i) ? i.GetString() : null;
            var orderId  = root.TryGetProperty("order_id", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString() : null;
            var status   = root.TryGetProperty("status", out var s) ? s.GetString() : null;
            var currency = root.TryGetProperty("currency", out var c) ? c.GetString() : null;

            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(status) ||
                !root.TryGetProperty("amount", out var a) || !a.TryGetInt64(out var amount))
                throw new PaymentGatewayException("Razorpay returned an unreadable payment.");

            return new GatewayPayment(id, orderId, status, amount, currency ?? string.Empty);
        }
        catch (JsonException ex)
        {
            throw new PaymentGatewayException("Razorpay returned a malformed payment response.", ex);
        }
    }

    public async Task<string> RefundPaymentAsync(
        string razorpayPaymentId, long amountInPaise, Guid bookingId, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post, $"v1/payments/{Uri.EscapeDataString(razorpayPaymentId)}/refund")
        {
            Content = JsonContent.Create(new RazorpayRefundRequest(amountInPaise, "normal", bookingId.ToString()))
        };
        var raw = await SendAsync(request, "refund payment", ct);

        try
        {
            var parsed = JsonSerializer.Deserialize<RazorpayOrderResponse>(raw);
            if (parsed is null || string.IsNullOrWhiteSpace(parsed.Id))
                throw new PaymentGatewayException("Razorpay refund response did not contain a refund id.", isTemporary: true);

            _logger.LogInformation(
                "[RAZORPAY] Refund {RefundId} created for payment {PaymentId} (booking {BookingId})",
                parsed.Id, razorpayPaymentId, bookingId);
            return parsed.Id;
        }
        catch (JsonException ex)
        {
            throw new PaymentGatewayException("Razorpay returned a malformed refund response.", ex, isTemporary: true);
        }
    }

    public async Task<string?> FindRefundAsync(
        string razorpayPaymentId, long amountInPaise, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"v1/payments/{Uri.EscapeDataString(razorpayPaymentId)}/refunds");
        var raw = await SendAsync(request, "look up the refunds", ct);

        try
        {
            var refunds = JsonSerializer.Deserialize<RazorpayRefundList>(raw)?.Items
                ?? throw new PaymentGatewayException("Razorpay returned an unreadable list of refunds.");

            // "pending" counts: Razorpay accepted the refund and is carrying it out.
            return refunds.FirstOrDefault(r =>
                !string.IsNullOrWhiteSpace(r.Id) && r.Amount >= amountInPaise && r.Status != "failed")?.Id;
        }
        catch (JsonException ex)
        {
            throw new PaymentGatewayException("Razorpay returned a malformed list of refunds.", ex);
        }
    }

    /// <summary>Sends an authenticated request; any network or non-2xx failure becomes a PaymentGatewayException.</summary>
    private async Task<string> SendAsync(HttpRequestMessage request, string what, CancellationToken ct)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_keyId}:{_keySecret}")));

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested) // network, timeout, or the circuit breaker is open
        {
            _logger.LogError(ex, "[RAZORPAY] Network failure trying to {What}", what);
            throw new PaymentGatewayException($"Razorpay is unreachable ({what}).", ex, isTemporary: true);
        }

        using (response)
        {
            var raw = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("[RAZORPAY] Could not {What}: {StatusCode} — {Body}",
                    what, response.StatusCode, raw);
                throw new PaymentGatewayException($"Razorpay rejected the request ({what}): HTTP {(int)response.StatusCode}.",
                    isTemporary: (int)response.StatusCode is 408 or 429 or >= 500);
            }
            return raw;
        }
    }

    private sealed record RazorpayRefundRequest(
        [property: JsonPropertyName("amount")]  long   Amount,
        [property: JsonPropertyName("speed")]   string Speed,
        [property: JsonPropertyName("receipt")] string Receipt);

    private sealed record RazorpayRefundList(
        [property: JsonPropertyName("items")] List<RazorpayRefund>? Items);

    private sealed record RazorpayRefund(
        [property: JsonPropertyName("id")]     string? Id,
        [property: JsonPropertyName("amount")] long    Amount,
        [property: JsonPropertyName("status")] string? Status);

    private sealed record RazorpayOrderRequest(
        [property: JsonPropertyName("amount")]   long   Amount,
        [property: JsonPropertyName("currency")] string Currency,
        [property: JsonPropertyName("receipt")]  string Receipt);

    private sealed record RazorpayOrderResponse(
        [property: JsonPropertyName("id")] string Id);
}
