namespace ParkEase.Notification.Application.Interfaces;

public interface IEmailTemplateService
{
    /// <summary>
    /// Renders the subject + HTML body for a given event type by substituting
    /// {Placeholder} tokens in the static template with values from <paramref name="data"/>.
    /// Throws KeyNotFoundException if no template is registered for eventType.
    /// </summary>
    (string Subject, string HtmlBody) Render(string eventType, IReadOnlyDictionary<string, string> data);
}
