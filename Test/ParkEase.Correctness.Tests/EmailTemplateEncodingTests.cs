extern alias NotificationInfra;

using System.Text.RegularExpressions;
using NotificationInfra::ParkEase.Notification.Infrastructure.Templates;
using ParkEase.Notification.Application.Templates;

namespace ParkEase.Correctness.Tests;

/// <summary>
/// User-supplied values (names, lot names, cancellation reasons...) must never reach an
/// HTML email body unencoded.
/// </summary>
[TestFixture]
public class EmailTemplateEncodingTests
{
    private const string Evil = "<script>alert(\"x\")</script> & 'q' <img src=x onerror=alert(1)>";

    private readonly EmailTemplateService _templates = new();

    private static IReadOnlyDictionary<string, string> AllPlaceholders(string value) =>
        new[] { "BookingId", "CancelReason", "CancelReasonText", "FinalAmount", "Amount", "GatewayOrderId", "LotName",
                "BusinessName", "FullName", "PlateNumber" }
            .ToDictionary(k => k, _ => value);

    [Test]
    public void CancelReasonText_WithScriptAndQuotes_IsEncodedInTheBody()
    {
        var (_, body) = _templates.Render(EmailTemplates.BookingCancelled,
            new Dictionary<string, string> { ["BookingId"] = "b-1", ["CancelReasonText"] = Evil });

        Assert.Multiple(() =>
        {
            Assert.That(body, Does.Not.Contain("<script"));
            Assert.That(body, Does.Not.Contain("<img"));
            Assert.That(body, Does.Contain("&lt;script&gt;alert(&quot;x&quot;)&lt;/script&gt;"));
            Assert.That(body, Does.Contain("&amp;"));
            Assert.That(body, Does.Contain("&#39;q&#39;"));
        });
    }

    [TestCase(EmailTemplates.UserRegistered)]
    [TestCase(EmailTemplates.UserSuspended)]
    [TestCase(EmailTemplates.UserReactivated)]
    [TestCase(EmailTemplates.PasswordChanged)]
    public void FullName_IsEncoded(string eventType)
    {
        var (_, body) = _templates.Render(eventType, new Dictionary<string, string> { ["FullName"] = Evil });

        Assert.That(body, Does.Not.Contain("<script").And.Not.Contain("<img"));
    }

    [Test]
    public void LotName_AndBusinessName_AndPlateNumber_AreEncoded()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_templates.Render(EmailTemplates.LotApproved,
                new Dictionary<string, string> { ["LotName"] = Evil }).HtmlBody, Does.Not.Contain("<script"));
            Assert.That(_templates.Render(EmailTemplates.ManagerApplicationApproved,
                new Dictionary<string, string> { ["BusinessName"] = Evil }).HtmlBody, Does.Not.Contain("<script"));
            Assert.That(_templates.Render(EmailTemplates.ManagerApplicationRejected,
                new Dictionary<string, string> { ["BusinessName"] = Evil }).HtmlBody, Does.Not.Contain("<script"));
            Assert.That(_templates.Render(EmailTemplates.VehicleDeactivated,
                new Dictionary<string, string> { ["PlateNumber"] = Evil }).HtmlBody, Does.Not.Contain("<script"));
        });
    }

    [Test]
    public void EveryTemplate_EncodesEveryPlaceholder()
    {
        foreach (var eventType in EmailTemplates.All.Keys)
        {
            var (_, body) = _templates.Render(eventType, AllPlaceholders(Evil));

            Assert.That(body, Does.Not.Contain("<script").And.Not.Contain("<img").And.Not.Contain("onerror=alert(1)>"),
                eventType);
        }
    }

    [Test]
    public void Body_KeepsItsOwnMarkup_AndOrdinaryValues()
    {
        var (_, body) = _templates.Render(EmailTemplates.BookingCancelled,
            new Dictionary<string, string> { ["BookingId"] = "b-1", ["CancelReasonText"] = "Changed my plans" });

        Assert.Multiple(() =>
        {
            Assert.That(body, Does.Contain("<strong>b-1</strong>"));
            Assert.That(body, Does.Contain("Changed my plans"));
        });
    }

    [Test]
    public void UnknownPlaceholder_IsLeftUntouched()
    {
        var (_, body) = _templates.Render(EmailTemplates.BookingCancelled,
            new Dictionary<string, string> { ["BookingId"] = "b-1" });

        Assert.That(Regex.IsMatch(body, @"\{CancelReasonText\}"), Is.True);
    }
}
