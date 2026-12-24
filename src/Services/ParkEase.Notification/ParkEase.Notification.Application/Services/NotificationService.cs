using Microsoft.Extensions.Logging;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Domain.Entities;
using ParkEase.Notification.Domain.Interfaces;

namespace ParkEase.Notification.Application.Services;

/// <summary>
/// Orchestrates: resolve user email -> render template -> send -> log, per spec §1.
/// Deliberately the only place that knows about all four collaborators — consumers
/// stay thin and just supply an eventType + template data dictionary.
/// </summary>
public sealed class NotificationService : INotificationService
{
    private readonly IAuthServiceClient        _authClient;
    private readonly IEmailTemplateService     _templates;
    private readonly IEmailSender              _emailSender;
    private readonly INotificationRepository   _repo;
    private readonly ILogger<NotificationService> _logger;

    public NotificationService(
        IAuthServiceClient authClient,
        IEmailTemplateService templates,
        IEmailSender emailSender,
        INotificationRepository repo,
        ILogger<NotificationService> logger)
    {
        _authClient  = authClient;
        _templates   = templates;
        _emailSender = emailSender;
        _repo        = repo;
        _logger      = logger;
    }

    public async Task SendByUserIdAsync(
        Guid recipientUserId,
        string eventType,
        Guid relatedEntityId,
        IReadOnlyDictionary<string, string> templateData,
        CancellationToken ct = default)
    {
        var meta = BuildMeta(eventType, templateData);

        UserContactInfo? contact;
        try
        {
            contact = await _authClient.GetUserContactAsync(recipientUserId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "[NOTIFICATION] Failed to resolve contact info for user {UserId} ({EventType}) — cannot send.",
                recipientUserId, eventType);
            await LogFailureAsync("unknown", eventType, relatedEntityId, $"Auth lookup failed: {ex.Message}", ct, meta);
            return;
        }

        if (contact is null)
        {
            _logger.LogWarning(
                "[NOTIFICATION] No user found for {UserId} ({EventType}) — skipping.",
                recipientUserId, eventType);
            await LogFailureAsync("unknown", eventType, relatedEntityId, "Recipient user not found in Auth service.", ct, meta);
            return;
        }

        await SendCoreAsync(contact.Email, eventType, relatedEntityId, templateData, ct, meta);
    }

    public Task SendDirectAsync(
        string recipientEmail,
        string eventType,
        Guid relatedEntityId,
        IReadOnlyDictionary<string, string> templateData,
        CancellationToken ct = default)
        => SendCoreAsync(recipientEmail, eventType, relatedEntityId, templateData, ct);

    private async Task SendCoreAsync(
        string recipientEmail,
        string eventType,
        Guid relatedEntityId,
        IReadOnlyDictionary<string, string> templateData,
        CancellationToken ct,
        SummaryMeta? prebuilt = null)
    {
        // Built once, before rendering, so every outcome (sent or failed) carries the same
        // driver-safe text. The message describes the event, never the failure.
        var meta = prebuilt ?? BuildMeta(eventType, templateData);

        string subject;
        string htmlBody;
        try
        {
            (subject, htmlBody) = _templates.Render(eventType, templateData);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[NOTIFICATION] Failed to render template for {EventType}", eventType);
            await LogFailureAsync(recipientEmail, eventType, relatedEntityId, $"Template render failed: {ex.Message}", ct, meta);
            return;
        }

        try
        {
            await _emailSender.SendAsync(recipientEmail, subject, htmlBody, ct);

            await _repo.AddAsync(
                NotificationLog.CreateSent(
                    recipientEmail, eventType, subject, relatedEntityId, meta.Title, meta.Message, meta.BookingId), ct);

            _logger.LogInformation(
                "[NOTIFICATION] Sent '{EventType}' to {Email} (related entity {RelatedEntityId})",
                eventType, recipientEmail, relatedEntityId);
        }
        catch (Exception ex)
        {
            // Never let a failed send crash the consumer — same philosophy as
            // RabbitMqEventPublisher across the other services (§4).
            _logger.LogWarning(ex,
                "[NOTIFICATION] Failed to send '{EventType}' to {Email}", eventType, recipientEmail);
            await LogFailureAsync(recipientEmail, eventType, relatedEntityId, ex.Message, ct, meta);
        }
    }

    /// <summary>Driver-safe text + booking link stored on a log row. Never throws.</summary>
    private readonly record struct SummaryMeta(string? Title, string? Message, Guid? BookingId);

    private SummaryMeta BuildMeta(string eventType, IReadOnlyDictionary<string, string>? data)
    {
        string? title = null, message = null;
        try
        {
            (title, message) = NotificationSummaries.Build(eventType, data);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[NOTIFICATION] Failed to build summary for {EventType}", eventType);
            try { (title, message) = NotificationSummaries.Fallback(eventType); }
            catch { /* leave null — the API falls back at read time */ }
        }

        Guid? bookingId = null;
        if (data is not null &&
            data.TryGetValue("BookingId", out var raw) &&
            Guid.TryParse(raw, out var parsed) &&
            parsed != Guid.Empty)
            bookingId = parsed;

        return new SummaryMeta(title, message, bookingId);
    }

    private async Task LogFailureAsync(
        string recipientEmail, string eventType, Guid relatedEntityId, string error, CancellationToken ct,
        SummaryMeta meta = default)
    {
        try
        {
            await _repo.AddAsync(
                NotificationLog.CreateFailed(
                    recipientEmail, eventType, eventType, relatedEntityId, error,
                    meta.Title, meta.Message, meta.BookingId), ct);
        }
        catch (Exception ex)
        {
            // Even logging the failure failed (e.g. DB down) — log and move on, never throw.
            _logger.LogError(ex, "[NOTIFICATION] Failed to persist failure log for {EventType}", eventType);
        }
    }
}
