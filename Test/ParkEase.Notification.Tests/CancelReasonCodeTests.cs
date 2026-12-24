using System.Text.Json;
using ParkEase.Booking.Domain.Events;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Infrastructure.Templates;

namespace ParkEase.Notification.Tests;

[TestFixture]
public class CancelReasonCodeTests
{
    private const string Raw = "Razorpay error: BAD_REQUEST";

    // ── code -> text ─────────────────────────────────────────────────────────

    [TestCase("PaymentTimeout", "The payment window expired.")]
    [TestCase("DriverCancelled", "You cancelled this booking.")]
    [TestCase("PaymentFailed", "Payment could not be completed.")]
    [TestCase("SpotUnavailable", "The spot was no longer available.")]
    [TestCase("Other", "The booking was cancelled.")]
    [TestCase("SomethingNew", "The booking was cancelled.")]
    [TestCase("paymenttimeout", "The payment window expired.")]
    [TestCase("DRIVERCANCELLED", "You cancelled this booking.")]
    [TestCase("  PaymentFailed ", "Payment could not be completed.")]
    public void Code_MapsToFixedText(string code, string expected)
        => Assert.That(NotificationSummaries.CancelReasonText(code, Raw), Is.EqualTo(expected));

    [Test]
    public void Code_WinsOverFreeText()
    {
        Assert.That(NotificationSummaries.CancelReasonText("DriverCancelled", "Payment was not received in time."),
            Is.EqualTo("You cancelled this booking."));
        // An unknown code is not "rescued" by the legacy sentence either.
        Assert.That(NotificationSummaries.CancelReasonText("Other", "Payment was not received in time."),
            Is.EqualTo("The booking was cancelled."));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void NoCode_FallsBackToLegacySentence(string? code)
        => Assert.That(NotificationSummaries.CancelReasonText(code, "Payment was not received in time."),
            Is.EqualTo("The payment window expired."));

    [TestCase(null)]
    [TestCase("")]
    [TestCase(Raw)]
    [TestCase("Changed my plans")]
    public void NoCodeAndNotLegacy_IsGeneric_NeverEchoed(string? reason)
        => Assert.That(NotificationSummaries.CancelReasonText(null, reason), Is.EqualTo("The booking was cancelled."));

    [Test]
    public void NullCodeAndNullReason_IsGeneric()
        => Assert.That(NotificationSummaries.CancelReasonText(null, null), Is.EqualTo("The booking was cancelled."));

    [Test]
    public void Summary_UsesTheCodeFromTemplateData()
    {
        var data = new Dictionary<string, string>
        {
            ["CancelReason"] = Raw,
            ["CancelReasonCode"] = "PaymentFailed",
            ["LotName"] = "Whitefield Central Lot",
            ["SpotNumber"] = "A-02",
        };

        var (title, message) = NotificationSummaries.Build("BookingCancelled", data);

        Assert.That(title, Is.EqualTo("Booking cancelled"));
        Assert.That(message, Is.EqualTo("Whitefield Central Lot, spot A-02. Payment could not be completed."));
    }

    [Test]
    public void Summary_OldEventWithoutCode_UsesLegacySentence()
        => Assert.That(
            NotificationSummaries.Build("BookingCancelled",
                new Dictionary<string, string> { ["CancelReason"] = "Payment was not received in time." }).Message,
            Is.EqualTo("The payment window expired."));

    // ── email ────────────────────────────────────────────────────────────────

    [TestCase("PaymentFailed", "Payment could not be completed.")]
    [TestCase(null, "The booking was cancelled.")]
    [TestCase("Other", "The booking was cancelled.")]
    public void CancellationEmail_NeverContainsRawReasonText(string? code, string friendly)
    {
        var data = new Dictionary<string, string>
        {
            ["BookingId"] = "b-1",
            ["CancelReason"] = Raw + " <script>alert(1)</script>",
            ["CancelReasonText"] = NotificationSummaries.CancelReasonText(code, Raw),
        };

        var (subject, body) = new EmailTemplateService().Render(EmailTemplates.BookingCancelled, data);

        Assert.Multiple(() =>
        {
            Assert.That(subject, Is.EqualTo("Booking Cancelled"));
            Assert.That(body, Does.Contain(friendly));
            Assert.That(body, Does.Contain("<strong>b-1</strong>"));
            Assert.That(body, Does.Not.Contain("Razorpay"));
            Assert.That(body, Does.Not.Contain("BAD_REQUEST"));
            Assert.That(body, Does.Not.Contain("script"));
            Assert.That(body, Does.Not.Contain("{"));
        });
    }

    [Test]
    public void CancellationTemplate_NoLongerReferencesTheRawKey()
        => Assert.That(EmailTemplates.All[EmailTemplates.BookingCancelled].Body,
            Does.Not.Contain("{CancelReason}").And.Contain("{CancelReasonText}"));

    // ── event contract ───────────────────────────────────────────────────────

    private const string OldJson = """
        { "BookingId": "11111111-2222-3333-4444-555555555555",
          "CancelReason": "Payment was not received in time.",
          "OccurredAt": "2026-11-02T10:00:00Z" }
        """;

    [Test]
    public void OldEventWithoutCode_Deserializes()
    {
        var viaStj = JsonSerializer.Deserialize<BookingCancelledEvent>(OldJson)!;
        var viaNewtonsoft = Newtonsoft.Json.JsonConvert.DeserializeObject<BookingCancelledEvent>(OldJson)!;

        Assert.That(viaStj.CancelReasonCode, Is.Null);
        Assert.That(viaNewtonsoft.CancelReasonCode, Is.Null);
        Assert.That(viaNewtonsoft.CancelReason, Is.EqualTo("Payment was not received in time."));
    }

    [Test]
    public void NewEventWithCode_Deserializes()
    {
        const string json = """
            { "BookingId": "11111111-2222-3333-4444-555555555555", "CancelReason": "x",
              "OccurredAt": "2026-11-02T10:00:00Z", "CancelReasonCode": "SpotUnavailable" }
            """;

        Assert.That(Newtonsoft.Json.JsonConvert.DeserializeObject<BookingCancelledEvent>(json)!.CancelReasonCode,
            Is.EqualTo("SpotUnavailable"));
    }
}
