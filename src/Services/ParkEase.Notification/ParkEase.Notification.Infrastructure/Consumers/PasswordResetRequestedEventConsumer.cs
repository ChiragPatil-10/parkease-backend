using MassTransit;
using Microsoft.Extensions.Configuration;
using ParkEase.Auth.Domain.Events;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;

namespace ParkEase.Notification.Infrastructure.Consumers;

/// <summary>
/// Builds the reset link from Frontend:BaseUrl and the URL-encoded token. This consumer never
/// logs the event or the token, and the link only goes into the email body: the notification
/// log row stores a fixed summary, not the body or the template data.
/// </summary>
public sealed class PasswordResetRequestedEventConsumer : IConsumer<PasswordResetRequestedEvent>
{
    public const string DefaultFrontendBaseUrl = "http://localhost:4200";
    public const int    DefaultExpiryMinutes   = 30;

    private readonly INotificationService _notifications;
    private readonly IConfiguration       _config;

    public PasswordResetRequestedEventConsumer(INotificationService notifications, IConfiguration config)
    {
        _notifications = notifications;
        _config        = config;
    }

    public async Task Consume(ConsumeContext<PasswordResetRequestedEvent> context)
    {
        var msg  = context.Message;
        var data = new Dictionary<string, string>
        {
            ["FullName"]      = msg.FullName,
            ["ResetLink"]     = BuildLink(_config["Frontend:BaseUrl"], msg.ResetToken),
            ["ExpiryMinutes"] = ExpiryMinutes(msg).ToString(System.Globalization.CultureInfo.InvariantCulture)
        };

        await _notifications.SendDirectAsync(
            msg.Email, EmailTemplates.PasswordResetRequested, msg.UserId, data, context.CancellationToken);
    }

    /// <summary>{BaseUrl}/reset-password?token={url-encoded token}. Blank BaseUrl uses the default.</summary>
    public static string BuildLink(string? baseUrl, string token)
    {
        var root = string.IsNullOrWhiteSpace(baseUrl) ? DefaultFrontendBaseUrl : baseUrl.Trim();
        return $"{root.TrimEnd('/')}/reset-password?token={Uri.EscapeDataString(token)}";
    }

    private static int ExpiryMinutes(PasswordResetRequestedEvent msg)
    {
        var minutes = (int)Math.Round((msg.ExpiresAtUtc - msg.OccurredAt).TotalMinutes);
        return minutes > 0 ? minutes : DefaultExpiryMinutes;
    }
}
