using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MimeKit;
using ParkEase.Notification.Application.Interfaces;

namespace ParkEase.Notification.Infrastructure.Email;

/// <summary>
/// Sends via Brevo's free SMTP relay (300 emails/day, no credit card) using MailKit,
/// per spec §4. Host/port/credentials are read from configuration, never hardcoded —
/// see appsettings.json's "Smtp" section. Throws on failure; NotificationService is
/// the layer responsible for catching and logging a Failed row.
/// </summary>
public sealed class BrevoEmailSender : IEmailSender
{
    private readonly IConfiguration _config;
    private readonly ILogger<BrevoEmailSender> _logger;

    public BrevoEmailSender(IConfiguration config, ILogger<BrevoEmailSender> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default)
    {
        var host       = _config["Smtp:Host"]       ?? throw new InvalidOperationException("Smtp:Host is missing.");
        var portStr    = _config["Smtp:Port"]        ?? throw new InvalidOperationException("Smtp:Port is missing.");
        var username   = _config["Smtp:Username"]    ?? throw new InvalidOperationException("Smtp:Username is missing.");
        var password   = _config["Smtp:Password"]    ?? throw new InvalidOperationException("Smtp:Password is missing.");
        var fromEmail  = _config["Smtp:FromEmail"]   ?? throw new InvalidOperationException("Smtp:FromEmail is missing.");
        var fromName   = _config["Smtp:FromName"]    ?? "ParkEase";

        if (!int.TryParse(portStr, out var port))
            throw new InvalidOperationException("Smtp:Port must be a valid integer.");

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(fromName, fromEmail));
        message.To.Add(MailboxAddress.Parse(toEmail));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        using var client = new SmtpClient();

        // Must be assigned BEFORE ConnectAsync — that's when the TLS handshake
        // actually happens. Logs the specific reason on failure (useful for
        // diagnosing network-level TLS interception/blocking) while still
        // correctly rejecting genuinely invalid certificates.
        client.ServerCertificateValidationCallback = (sender, certificate, chain, errors) =>
        {
            if (errors != System.Net.Security.SslPolicyErrors.None)
            {
                _logger.LogWarning("TLS validation issue connecting to {Host}: {Errors}", host, errors);

                if (chain != null)
                {
                    foreach (var status in chain.ChainStatus)
                    {
                        _logger.LogWarning("Certificate chain status: {Status} - {Info}",
                            status.Status, status.StatusInformation);
                    }
                }
            }

            return errors == System.Net.Security.SslPolicyErrors.None;
        };

        try
        {
            await client.ConnectAsync(host, port, SecureSocketOptions.StartTls, ct);
            await client.AuthenticateAsync(username, password, ct);
            await client.SendAsync(message, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SMTP Error sending to {ToEmail}", toEmail);
            throw;
        }
        finally
        {
            if (client.IsConnected)
                await client.DisconnectAsync(true, ct);
        }

        _logger.LogInformation("[SMTP] Sent '{Subject}' to {ToEmail} via Brevo", subject, toEmail);
    }
}