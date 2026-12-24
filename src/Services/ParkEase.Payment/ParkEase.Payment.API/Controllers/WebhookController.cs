using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParkEase.Payment.Application.Services;

namespace ParkEase.Payment.API.Controllers;

/// <summary>
/// Razorpay webhook. Anonymous (Razorpay has no JWT) but authenticated by the
/// X-Razorpay-Signature HMAC over the raw request body, using Razorpay:WebhookSecret.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/payments/webhook")]
public sealed class WebhookController : ControllerBase
{
    private const int MaxBodyBytes = 1024 * 1024;

    private readonly PaymentWebhookService _webhook;

    public WebhookController(PaymentWebhookService webhook) => _webhook = webhook;

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        // The signature covers the exact bytes Razorpay sent, so read them untouched (no model binding).
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await Request.Body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes)
                return StatusCode(StatusCodes.Status413PayloadTooLarge);
            buffer.Write(chunk, 0, read);
        }

        var signature = Request.Headers["X-Razorpay-Signature"].ToString();
        var result = await _webhook.HandleAsync(buffer.ToArray(), signature, ct);

        return result switch
        {
            WebhookResult.NotConfigured    => StatusCode(StatusCodes.Status503ServiceUnavailable,
                                                new { success = false, message = "Webhook is not configured." }),
            WebhookResult.InvalidSignature => BadRequest(new { success = false, message = "Invalid signature." }),
            _                              => Ok(new { success = true })
        };
    }
}
