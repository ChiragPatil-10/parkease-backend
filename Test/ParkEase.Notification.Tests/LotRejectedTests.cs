using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Mapping;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Domain.Entities;
using ParkEase.Notification.Infrastructure.Consumers;
using ParkEase.Notification.Infrastructure.Templates;
using ParkEase.ParkingLot.Domain.Events;

namespace ParkEase.Notification.Tests;

[TestFixture]
public class LotRejectedTests
{
    private sealed record Sent(Guid UserId, string EventType, Guid RelatedId, Dictionary<string, string> Data);

    private sealed class RecordingNotifications : INotificationService
    {
        public List<Sent> ByUser { get; } = new();
        public int Direct;

        public Task SendByUserIdAsync(Guid recipientUserId, string eventType, Guid relatedEntityId,
            IReadOnlyDictionary<string, string> templateData, CancellationToken ct = default)
        {
            ByUser.Add(new Sent(recipientUserId, eventType, relatedEntityId, new Dictionary<string, string>(templateData)));
            return Task.CompletedTask;
        }

        public Task SendDirectAsync(string recipientEmail, string eventType, Guid relatedEntityId,
            IReadOnlyDictionary<string, string> templateData, CancellationToken ct = default)
        {
            Direct++;
            return Task.CompletedTask;
        }
    }

    private static readonly EmailTemplateService Templates = new();

    // ── consumer ─────────────────────────────────────────────────────────────

    private static async Task<(RecordingNotifications Notifications, ServiceProvider Provider)> StartAsync()
    {
        var notifications = new RecordingNotifications();
        var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<INotificationService>(notifications)
            .AddMassTransitTestHarness(x => x.AddConsumer<LotRejectedEventConsumer>())
            .BuildServiceProvider(true);
        await provider.GetRequiredService<ITestHarness>().Start();
        return (notifications, provider);
    }

    [Test]
    public async Task Consumer_EmailsTheManager_WithLotAsRelatedEntity()
    {
        var (notifications, provider) = await StartAsync();
        await using var _ = provider;
        var harness = provider.GetRequiredService<ITestHarness>();
        var manager = Guid.NewGuid();
        var lot = Guid.NewGuid();

        await harness.Bus.Publish(new LotRejectedEvent(lot, manager, "Central Lot", "Add photos", DateTime.UtcNow));

        Assert.That(await harness.Consumed.Any<LotRejectedEvent>(), Is.True);
        var sent = notifications.ByUser.Single();
        Assert.Multiple(() =>
        {
            Assert.That(sent.UserId, Is.EqualTo(manager));
            Assert.That(sent.EventType, Is.EqualTo("LotRejected"));
            Assert.That(sent.RelatedId, Is.EqualTo(lot));
            Assert.That(sent.Data["LotName"], Is.EqualTo("Central Lot"));
            Assert.That(sent.Data["Feedback"], Is.EqualTo("Add photos"));
            Assert.That(notifications.Direct, Is.Zero);
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task Consumer_WithNoFeedback_UsesTheNoFeedbackSentence(string? feedback)
    {
        var (notifications, provider) = await StartAsync();
        await using var _ = provider;
        var harness = provider.GetRequiredService<ITestHarness>();

        await harness.Bus.Publish(new LotRejectedEvent(Guid.NewGuid(), Guid.NewGuid(), "Lot", feedback, DateTime.UtcNow));
        await harness.Consumed.Any<LotRejectedEvent>();

        Assert.That(notifications.ByUser.Single().Data["Feedback"], Is.EqualTo("No feedback was given."));
    }

    [Test]
    public void Consumer_IsRegisteredLikeTheOthers()
    {
        var registration = File.ReadAllText(FindFile("ParkEase.Notification.API", "Extensions", "ServiceCollectionExtensions.cs"));

        Assert.That(registration, Does.Contain("x.AddConsumer<LotRejectedEventConsumer>();"));
        Assert.That(registration, Does.Contain("x.AddConsumer<LotApprovedEventConsumer>();"));
    }

    // ── template ─────────────────────────────────────────────────────────────

    [Test]
    public void Template_HasTheSubject_AndShowsLotNameAndFeedback()
    {
        var (subject, body) = Templates.Render("LotRejected", new Dictionary<string, string>
        {
            ["LotName"] = "Central Lot",
            ["Feedback"] = "Please add photos",
        });

        Assert.Multiple(() =>
        {
            Assert.That(subject, Is.EqualTo("Parking Lot Not Approved"));
            Assert.That(body, Does.Contain("Your parking lot '<strong>Central Lot</strong>' was not approved."));
            Assert.That(body, Does.Contain("Please add photos"));
            Assert.That(body, Does.Not.Contain("{"));
        });
    }

    [Test]
    public void Template_WithNoFeedbackSentence_ShowsIt()
    {
        var (_, body) = Templates.Render("LotRejected", new Dictionary<string, string>
        {
            ["LotName"] = "Central Lot",
            ["Feedback"] = LotRejectedEventConsumer.NoFeedbackText,
        });

        Assert.That(body, Does.Contain("No feedback was given."));
    }

    [Test]
    public void Template_EncodesHtmlInFeedbackAndLotName()
    {
        const string evil = "<script>alert('x')</script><img src=x onerror=alert(1)>";

        var (subject, body) = Templates.Render("LotRejected", new Dictionary<string, string>
        {
            ["LotName"] = evil,
            ["Feedback"] = evil,
        });

        Assert.Multiple(() =>
        {
            Assert.That(body, Does.Not.Contain("<script").And.Not.Contain("<img"));
            Assert.That(body, Does.Contain("&lt;script&gt;"));
            Assert.That(subject, Is.EqualTo("Parking Lot Not Approved"));
        });
    }

    [Test]
    public void Template_IsRegistered_AndTheConstantMatches()
    {
        Assert.That(EmailTemplates.LotRejected, Is.EqualTo("LotRejected"));
        Assert.That(EmailTemplates.All.ContainsKey("LotRejected"), Is.True);
    }

    // ── in-app summary ───────────────────────────────────────────────────────

    [Test]
    public void Summary_IsFixed_AndNeverEchoesFeedback()
    {
        var expected = ("Parking lot not approved", (string?)"Your parking lot was not approved. Open My Lots to see the feedback.");

        var withFeedback = NotificationSummaries.Build("LotRejected", new Dictionary<string, string>
        {
            ["LotName"] = "Central Lot",
            ["Feedback"] = "super secret admin text",
        });

        Assert.That(withFeedback, Is.EqualTo(expected));
        Assert.That(NotificationSummaries.Fallback("LotRejected"), Is.EqualTo(expected));
        Assert.That(withFeedback.Message, Does.Not.Contain("secret"));
    }

    [Test]
    public void History_HasNoBookingId_ForLotRejectedRows()
    {
        var lot = Guid.NewGuid();
        var (title, message) = NotificationSummaries.Build("LotRejected", new Dictionary<string, string>());
        var log = NotificationLog.CreateSent("m@example.test", "LotRejected", "Parking Lot Not Approved", lot, title, message, null);

        var row = NotificationHistoryMapper.ToResponse(log);

        Assert.Multiple(() =>
        {
            Assert.That(row.BookingId, Is.Null);
            Assert.That(row.Title, Is.EqualTo("Parking lot not approved"));
            Assert.That(row.Message, Is.EqualTo("Your parking lot was not approved. Open My Lots to see the feedback."));
        });
    }

    private static string FindFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(new[] { dir.FullName, "src", "Services", "ParkEase.Notification" }.Concat(parts).ToArray());
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException(string.Join('/', parts));
    }
}
