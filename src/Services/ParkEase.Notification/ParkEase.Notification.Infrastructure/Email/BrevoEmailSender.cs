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
/// see appsettings.json's "Smtp" section. Throws on failure (EmailRejectedException when
/// a retry cannot help); NotificationService decides what happens then.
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
        var host       = _config["Smtp:Host"]       ?? throw new EmailRejectedException("Smtp:Host is missing.");
        var portStr    = _config["Smtp:Port"]        ?? throw new EmailRejectedException("Smtp:Port is missing.");
        var username   = _config["Smtp:Username"]    ?? throw new EmailRejectedException("Smtp:Username is missing.");
        var password   = _config["Smtp:Password"]    ?? throw new EmailRejectedException("Smtp:Password is missing.");
        var fromEmail  = _config["Smtp:FromEmail"]   ?? throw new EmailRejectedException("Smtp:FromEmail is missing.");
        var fromName   = _config["Smtp:FromName"]    ?? "ParkEase";

        if (!int.TryParse(portStr, out var port))
            throw new EmailRejectedException("Smtp:Port must be a valid integer.");

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(fromName, fromEmail));
        if (!MailboxAddress.TryParse(toEmail, out var recipient))
            throw new EmailRejectedException("The recipient address is not valid.");
        message.To.Add(recipient);
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        using var client = new SmtpClient { Timeout = 20_000 }; // the default is two minutes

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
        catch (SmtpCommandException ex) when ((int)ex.StatusCode >= 500)
        {
            throw new EmailRejectedException($"The mail server refused the email ({(int)ex.StatusCode}).", ex);
        }

        // The email is accepted. A problem while saying goodbye must not make it look unsent.
        try { await client.DisconnectAsync(true, ct); }
        catch (Exception ex) { _logger.LogDebug(ex, "[SMTP] Disconnect failed"); }
    }
}