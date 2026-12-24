using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using ParkEase.Auth.Domain.Events;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Infrastructure.Consumers;
using ParkEase.Notification.Infrastructure.Templates;

namespace ParkEase.Notification.Tests;

/// <summary>LT-08 (manager rejection feedback) and LT-06 (lot approved wording).</summary>
[TestFixture]
public class ManagerAndLotEmailWordingTests
{
    private sealed class RecordingNotifications : INotificationService
    {
        public List<(string Email, string EventType, Dictionary<string, string> Data)> Direct { get; } = new();

        public Task SendByUserIdAsync(Guid recipientUserId, string eventType, Guid relatedEntityId,
            IReadOnlyDictionary<string, string> templateData, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task SendDirectAsync(string recipientEmail, string eventType, Guid relatedEntityId,
            IReadOnlyDictionary<string, string> templateData, CancellationToken ct = default)
        {
            Direct.Add((recipientEmail, eventType, new Dictionary<string, string>(templateData)));
            return Task.CompletedTask;
        }
    }

    private static readonly EmailTemplateService Templates = new();

    private static async Task<Dictionary<string, string>> ConsumeAsync(string? feedback)
    {
        var notifications = new RecordingNotifications();
        await using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<INotificationService>(notifications)
            .AddMassTransitTestHarness(x => x.AddConsumer<ManagerApplicationRejectedEventConsumer>())
            .BuildServiceProvider(true);
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        await harness.Bus.Publish(new ManagerApplicationRejectedEvent(
            Guid.NewGuid(), "max@example.test", "Max", "Max Parking", DateTime.UtcNow, feedback));
        Assert.That(await harness.Consumed.Any<ManagerApplicationRejectedEvent>(), Is.True);

        var sent = notifications.Direct.Single();
        Assert.That(sent.EventType, Is.EqualTo(EmailTemplates.ManagerApplicationRejected));
        return sent.Data;
    }

    [Test]
    public async Task RejectedManagerConsumer_PassesTheTrimmedFeedback()
        => Assert.That((await ConsumeAsync("  Please add a licence.  "))["Feedback"], Is.EqualTo("Please add a licence."));

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task RejectedManagerConsumer_WithNoFeedback_UsesTheNoFeedbackText(string? feedback)
        => Assert.That((await ConsumeAsync(feedback))["Feedback"], Is.EqualTo("No feedback was given."));

    [Test]
    public void RejectedManagerEmail_ShowsTheFeedback_AndKeepsTheSubject()
    {
        var (subject, body) = Templates.Render(EmailTemplates.ManagerApplicationRejected, new Dictionary<string, string>
        {
            ["BusinessName"] = "Max Parking",
            ["Feedback"]     = "Please add a licence.",
        });

        Assert.That(subject, Is.EqualTo("Manager Application Update"));
        Assert.That(body, Does.Contain("was not approved."));
        Assert.That(body, Does.Contain("<strong>Admin feedback:</strong> Please add a licence."));
        Assert.That(body, Does.Not.Contain("{"));
    }

    [Test]
    public void RejectedManagerEmail_WithNoFeedbackText_LeavesNoPlaceholder()
    {
        var (_, body) = Templates.Render(EmailTemplates.ManagerApplicationRejected, new Dictionary<string, string>
        {
            ["BusinessName"] = "Max Parking",
            ["Feedback"]     = LotRejectedEventConsumer.NoFeedbackText,
        });

        Assert.That(body, Does.Contain("No feedback was given."));
        Assert.That(body, Does.Not.Contain("{"));
    }

    [Test]
    public void RejectedManagerEmail_EncodesHtmlInTheFeedback()
    {
        var (_, body) = Templates.Render(EmailTemplates.ManagerApplicationRejected, new Dictionary<string, string>
        {
            ["BusinessName"] = "Biz",
            ["Feedback"]     = "<script>alert(1)</script>",
        });

        Assert.That(body, Does.Not.Contain("<script>"));
        Assert.That(body, Does.Contain("&lt;script&gt;"));
    }

    [Test]
    public void RejectedManagerEvent_FromAnOldMessageWithoutFeedback_HasNullFeedback()
        => Assert.That(new ManagerApplicationRejectedEvent(Guid.NewGuid(), "a@b.test", "A", "B", DateTime.UtcNow).Feedback, Is.Null);

    [Test]
    public void LotApprovedEmail_UsesTheApprovedWording()
    {
        var (subject, body) = Templates.Render(EmailTemplates.LotApproved,
            new Dictionary<string, string> { ["LotName"] = "Central Lot" });

        Assert.That(subject, Is.EqualTo("Your Parking Lot is Approved"));
        Assert.That(body, Does.Contain(
            "Your parking lot '<strong>Central Lot</strong>' has been approved. It stays closed to drivers until you open it from My Lots."));
        Assert.That(body, Does.Not.Contain("live"));
    }
}
