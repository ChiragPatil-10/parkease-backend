using System.Net;
using System.Text.RegularExpressions;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;

namespace ParkEase.Notification.Infrastructure.Templates;

public sealed partial class EmailTemplateService : IEmailTemplateService
{
    public (string Subject, string HtmlBody) Render(string eventType, IReadOnlyDictionary<string, string> data)
    {
        if (!EmailTemplates.All.TryGetValue(eventType, out var template))
            throw new KeyNotFoundException($"No email template registered for event type '{eventType}'.");

        // Values can originate from users (names, lot names, cancellation reasons...).
        // The body is HTML, so every substituted value is HTML-encoded; the template's own
        // markup is trusted and left alone. The subject is a plain-text header, so it is not
        // HTML-encoded (that would show "&amp;") but line breaks are removed to prevent
        // header injection.
        return (Substitute(template.Subject, data, SubjectValue),
                Substitute(template.Body, data, WebUtility.HtmlEncode));
    }

    private static string SubjectValue(string value)
        => value.Replace("\r", " ").Replace("\n", " ");

    private static string Substitute(
        string template, IReadOnlyDictionary<string, string> data, Func<string, string> encode)
        => PlaceholderRegex().Replace(template, m =>
            data.TryGetValue(m.Groups[1].Value, out var value) ? encode(value ?? string.Empty) : m.Value);

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex PlaceholderRegex();
}
