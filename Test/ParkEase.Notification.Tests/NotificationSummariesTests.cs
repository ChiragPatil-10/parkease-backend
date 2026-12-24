using ParkEase.Notification.Application.Templates;

namespace ParkEase.Notification.Tests;

[TestFixture]
public class NotificationSummariesTests
{
    private const string Lot  = "Whitefield Central Lot";
    private const string Spot = "A-02";

    private static Dictionary<string, string> Data(
        string? lot = Lot, string? spot = Spot, string? amount = null, string? reason = null)
    {
        var d = new Dictionary<string, string>();
        if (lot is not null) d["LotName"] = lot;
        if (spot is not null) d["SpotNumber"] = spot;
        if (amount is not null) d["AmountPlain"] = amount;
        if (reason is not null) d["CancelReason"] = reason;
        return d;
    }

    private static string[] AllEventTypes => EmailTemplates.All.Keys.ToArray();

    // ── coverage / safety ────────────────────────────────────────────────────

    [TestCaseSource(nameof(AllEventTypes))]
    public void EveryTemplateEvent_HasASpecificSummary(string eventType)
    {
        var (title, message) = NotificationSummaries.Fallback(eventType);

        Assert.That(title, Is.Not.EqualTo("Notification"), $"{eventType} has no summary");
        Assert.That(message, Is.Not.Null.And.Not.Empty);
    }

    [TestCaseSource(nameof(AllEventTypes))]
    public void NoOutput_ContainsPlaceholdersNullOrRawReason(string eventType)
    {
        const string raw = "Razorpay error: BAD_REQUEST secret-detail";
        var inputs = new[]
        {
            Data(),
            Data(lot: null, spot: null),
            Data(lot: null),
            Data(spot: null),
            Data(amount: "120", reason: raw),
            Data(amount: "120.5", reason: raw),
            Data(lot: null, spot: null, amount: "not-a-number", reason: raw),
            new Dictionary<string, string>(),
        };

        foreach (var data in inputs)
        {
            var (title, message) = NotificationSummaries.Build(eventType, data);
            foreach (var text in new[] { title, message ?? "" })
            {
                Assert.That(text, Does.Not.Contain("{"), text);
                Assert.That(text, Does.Not.Contain("}"), text);
                Assert.That(text, Does.Not.Contain("null").IgnoreCase, text);
                Assert.That(text, Does.Not.Contain("razorpay").IgnoreCase, text);
                Assert.That(text, Does.Not.Contain("BAD_REQUEST"), text);
                Assert.That(text, Does.Not.Contain("secret-detail"), text);
                Assert.That(text, Does.Not.EndWith("₹"), text);
                Assert.That(text, Does.Not.Contain("₹ "), text);
                Assert.That(text, Does.Not.Contain("<"), text);
            }
        }
    }

    [Test]
    public void UnknownEventType_IsGenericWithNoMessage()
    {
        Assert.That(NotificationSummaries.Build("Whatever", Data()), Is.EqualTo(("Notification", (string?)null)));
        Assert.That(NotificationSummaries.Fallback("Whatever"), Is.EqualTo(("Notification", (string?)null)));
    }

    [Test]
    public void NullData_DoesNotThrow()
        => Assert.That(NotificationSummaries.Build("BookingConfirmed", null).Title, Is.EqualTo("Booking confirmed"));

    // ── cancel reasons ───────────────────────────────────────────────────────

    [TestCase("PaymentTimeout", "The payment window expired.")]
    [TestCase("Payment was not received in time.", "The payment window expired.")]
    [TestCase("DriverCancelled", "You cancelled this booking.")]
    [TestCase("PaymentFailed", "Payment could not be completed.")]
    [TestCase("SpotUnavailable", "The spot was no longer available.")]
    [TestCase("Other", "The booking was cancelled.")]
    [TestCase("", "The booking was cancelled.")]
    [TestCase("Razorpay error: BAD_REQUEST", "The booking was cancelled.")]
    [TestCase("Changed my plans, call me on 555", "The booking was cancelled.")]
    public void CancelReason_IsMappedOnlyFromKnownValues(string reason, string expected)
    {
        var (title, message) = NotificationSummaries.Build("BookingCancelled", Data(lot: null, spot: null, reason: reason));

        Assert.That(title, Is.EqualTo("Booking cancelled"));
        Assert.That(message, Is.EqualTo(expected));
    }

    [TestCase("paymenttimeout")]
    [TestCase("PAYMENTTIMEOUT")]
    [TestCase("payment was NOT received in time.")]
    public void CancelReason_MatchIsCaseInsensitive(string reason)
        => Assert.That(
            NotificationSummaries.Build("BookingCancelled", Data(lot: null, spot: null, reason: reason)).Message,
            Is.EqualTo("The payment window expired."));

    [Test]
    public void CancelReason_WithContext_IsPrefixedByContext()
        => Assert.That(
            NotificationSummaries.Build("BookingCancelled", Data(reason: "PaymentFailed")).Message,
            Is.EqualTo("Whitefield Central Lot, spot A-02. Payment could not be completed."));

    [Test]
    public void CancelReason_Missing_GivesGenericText()
        => Assert.That(
            NotificationSummaries.Build("BookingCancelled", Data()).Message,
            Is.EqualTo("Whitefield Central Lot, spot A-02. The booking was cancelled."));

    // ── context ──────────────────────────────────────────────────────────────

    [Test]
    public void Context_BothLotAndSpot()
        => Assert.That(NotificationSummaries.Build("BookingConfirmed", Data()).Message,
            Is.EqualTo("Whitefield Central Lot, spot A-02."));

    [Test]
    public void Context_LotOnly()
        => Assert.That(NotificationSummaries.Build("BookingConfirmed", Data(spot: null)).Message,
            Is.EqualTo("Whitefield Central Lot."));

    [Test]
    public void Context_SpotOnly()
        => Assert.That(NotificationSummaries.Build("BookingConfirmed", Data(lot: null)).Message,
            Is.EqualTo("Spot A-02."));

    [Test]
    public void Context_None()
        => Assert.That(NotificationSummaries.Build("BookingConfirmed", Data(lot: null, spot: null)).Message,
            Is.EqualTo("Your parking spot is reserved."));

    [Test]
    public void Context_BlankValues_AreTreatedAsMissing()
        => Assert.That(NotificationSummaries.Build("BookingConfirmed", Data(lot: "  ", spot: "")).Message,
            Is.EqualTo("Your parking spot is reserved."));

    // ── the rest of the per-event texts ──────────────────────────────────────

    [Test]
    public void BookingCreated_WithAndWithoutContext()
    {
        Assert.That(NotificationSummaries.Build("BookingCreated", Data()),
            Is.EqualTo(("Booking created", (string?)"Complete payment to confirm your booking at Whitefield Central Lot, spot A-02.")));
        Assert.That(NotificationSummaries.Build("BookingCreated", Data(lot: null, spot: null)),
            Is.EqualTo(("Booking created", (string?)"Complete payment to confirm your booking.")));
    }

    [Test]
    public void BookingNoShow_WithAndWithoutContext()
    {
        Assert.That(NotificationSummaries.Build("BookingNoShow", Data()),
            Is.EqualTo(("Reservation missed", (string?)"Whitefield Central Lot, spot A-02. The spot was released.")));
        Assert.That(NotificationSummaries.Build("BookingNoShow", Data(lot: null, spot: null)),
            Is.EqualTo(("Reservation missed", (string?)"The spot was released.")));
    }

    [TestCase("VehicleDeactivated", "Vehicle removed", "A vehicle was removed from your account.")]
    [TestCase("LotApproved", "Parking lot approved", "Your parking lot was approved. Open it from My Lots when you are ready for bookings.")]
    [TestCase("ManagerApplicationApproved", "Application approved", "Your manager application was approved.")]
    [TestCase("ManagerApplicationRejected", "Application update", "Your manager application was not approved. See your email for the admin's feedback.")]
    [TestCase("UserSuspended", "Account suspended", "Your account was suspended. Contact support if you think this is a mistake.")]
    [TestCase("UserReactivated", "Account reactivated", "Your account is active again.")]
    [TestCase("PasswordChanged", "Password changed", "Your password was changed.")]
    [TestCase("UserRegistered", "Welcome to ParkEase", "Your account was created.")]
    public void FixedTexts(string eventType, string title, string message)
        => Assert.That(NotificationSummaries.Build(eventType, new Dictionary<string, string> { ["LotName"] = "ignored" }),
            Is.EqualTo((title, (string?)message)));

    // ── money ────────────────────────────────────────────────────────────────

    [TestCase("120", "Total charged ₹120 at Whitefield Central Lot, spot A-02")]
    [TestCase("120.00", "Total charged ₹120 at Whitefield Central Lot, spot A-02")]
    [TestCase("120.5", "Total charged ₹120.50 at Whitefield Central Lot, spot A-02")]
    [TestCase("120.50", "Total charged ₹120.50 at Whitefield Central Lot, spot A-02")]
    public void Completed_FormatsMoney(string amount, string expected)
    {
        var (title, message) = NotificationSummaries.Build("BookingCompleted", Data(amount: amount));
        Assert.That(title, Is.EqualTo("Checked out"));
        Assert.That(message, Is.EqualTo(expected));
    }

    [Test]
    public void Completed_WithoutContext()
        => Assert.That(NotificationSummaries.Build("BookingCompleted", Data(lot: null, spot: null, amount: "120")).Message,
            Is.EqualTo("Total charged ₹120"));

    [Test]
    public void Payment_WithMoneyAndContext()
    {
        Assert.That(NotificationSummaries.Build("PaymentCaptured", Data(amount: "120")),
            Is.EqualTo(("Payment received", (string?)"₹120 paid for your booking at Whitefield Central Lot, spot A-02.")));
        Assert.That(NotificationSummaries.Build("PaymentRefunded", Data(amount: "120.5")),
            Is.EqualTo(("Refund processed", (string?)"₹120.50 refunded for your booking at Whitefield Central Lot, spot A-02.")));
    }

    [Test]
    public void Payment_WithMoneyWithoutContext()
    {
        Assert.That(NotificationSummaries.Build("PaymentCaptured", Data(lot: null, spot: null, amount: "120")).Message,
            Is.EqualTo("₹120 paid for your booking."));
        Assert.That(NotificationSummaries.Build("PaymentRefunded", Data(lot: null, spot: null, amount: "120.5")).Message,
            Is.EqualTo("₹120.50 refunded for your booking."));
    }

    [TestCase("PaymentCaptured")]
    [TestCase("PaymentRefunded")]
    [TestCase("BookingCompleted")]
    public void MissingOrInvalidAmount_DropsTheAmountPart(string eventType)
    {
        foreach (var amount in new string?[] { null, "", "abc" })
        {
            var message = NotificationSummaries.Build(eventType, Data(amount: amount)).Message!;
            Assert.That(message, Does.Not.Contain("₹"));
            Assert.That(message, Does.Not.Contain("{"));
            Assert.That(message, Does.EndWith("."));
        }
    }

    [Test]
    public void Money_UsesInvariantCulture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.That(NotificationSummaries.Build("PaymentCaptured", Data(lot: null, spot: null, amount: "120.5")).Message,
                Is.EqualTo("₹120.50 paid for your booking."));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
    }

    // ── truncation ───────────────────────────────────────────────────────────

    [Test]
    public void Output_IsTruncatedToColumnLengths()
    {
        var (title, message) = NotificationSummaries.Build("BookingCancelled",
            Data(lot: new string('L', 500), spot: new string('S', 500), reason: "PaymentFailed"));

        Assert.That(title.Length, Is.LessThanOrEqualTo(120));
        Assert.That(message!.Length, Is.LessThanOrEqualTo(300));
    }
}
