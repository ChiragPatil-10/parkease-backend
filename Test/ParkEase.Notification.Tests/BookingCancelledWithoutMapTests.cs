using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using ParkEase.Booking.Domain.Events;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Domain.Interfaces;
using ParkEase.Notification.Infrastructure.Consumers;

namespace ParkEase.Notification.Tests;

/// <summary>
/// A booking cancelled before BookingCreatedEvent was ever published has no BookingDriverMap row;
/// the cancel email must then come from the fields carried by the event itself.
/// </summary>
[TestFixture]
public class BookingCancelledWithoutMapTests
{
    private static readonly Guid BookingId = Guid.NewGuid();
    private static readonly Guid DriverId  = Guid.NewGuid();

    private sealed record Sent(Guid UserId, string EventType, Guid EntityId, IReadOnlyDictionary<string, string> Data);

    private sealed class FakeNotifications : INotificationService
    {
        public List<Sent> Sent { get; } = new();

        public Task SendByUserIdAsync(Guid recipientUserId, string eventType, Guid relatedEntityId,
            IReadOnlyDictionary<string, string> templateData, CancellationToken ct = default)
        {
            Sent.Add(new Sent(recipientUserId, eventType, relatedEntityId, templateData));
            return Task.CompletedTask;
        }

        public Task SendDirectAsync(string recipientEmail, string eventType, Guid relatedEntityId,
            IReadOnlyDictionary<string, string> templateData, CancellationToken ct = default)
            => throw new NotSupportedException();
    }

    private sealed class FakeContext : IBookingContextRepository
    {
        public List<(Guid BookingId, Guid DriverId, string? Lot, string? Spot, decimal? Amount)> Saved { get; } = new();

        public Task<BookingContext?> GetContextAsync(Guid bookingId, CancellationToken ct = default)
            => Task.FromResult<BookingContext?>(null); // no map row

        public Task SaveContextAsync(Guid bookingId, Guid driverId, string? lotName, string? spotNumber,
            decimal? totalAmount, CancellationToken ct = default)
        {
            Saved.Add((bookingId, driverId, lotName, spotNumber, totalAmount));
            return Task.CompletedTask;
        }
    }

    private static async Task<(FakeNotifications Notifications, FakeContext Context)> Run(BookingCancelledEvent msg)
    {
        var notifications = new FakeNotifications();
        var context = new FakeContext();
        await using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<INotificationService>(notifications)
            .AddSingleton<IBookingContextRepository>(context)
            .AddMassTransitTestHarness(x => x.AddConsumer<BookingCancelledEventConsumer>())
            .BuildServiceProvider(true);

        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();
        try
        {
            await harness.Bus.Publish(msg);
            await harness.Consumed.Any<BookingCancelledEvent>();
            var consumer = harness.GetConsumerHarness<BookingCancelledEventConsumer>();
            await consumer.Consumed.Any<BookingCancelledEvent>();
        }
        finally
        {
            await harness.Stop();
        }
        return (notifications, context);
    }

    [Test]
    public async Task NoMapRow_ButDriverIdInTheMessage_SendsTheCancelEmail_AndSavesTheContext()
    {
        var (notifications, context) = await Run(new BookingCancelledEvent(
            BookingId, "Payment was not received in time.", DateTime.UtcNow, "PaymentTimeout",
            DriverId, "Central Plaza", "A-02", 20m));

        Assert.That(notifications.Sent, Has.Count.EqualTo(1));
        var sent = notifications.Sent[0];
        Assert.Multiple(() =>
        {
            Assert.That(sent.UserId, Is.EqualTo(DriverId));
            Assert.That(sent.EventType, Is.EqualTo(EmailTemplates.BookingCancelled));
            Assert.That(sent.EntityId, Is.EqualTo(BookingId));
            Assert.That(sent.Data["LotName"], Is.EqualTo("Central Plaza"));
            Assert.That(sent.Data["SpotNumber"], Is.EqualTo("A-02"));
            Assert.That(context.Saved, Is.EqualTo(new[] { (BookingId, DriverId, (string?)"Central Plaza", (string?)"A-02", (decimal?)20m) }));
        });
    }

    [Test]
    public async Task NoMapRow_AndNoDriverIdInTheMessage_Skips()
    {
        var (notifications, context) = await Run(new BookingCancelledEvent(BookingId, "x", DateTime.UtcNow));

        Assert.That(notifications.Sent, Is.Empty);
        Assert.That(context.Saved, Is.Empty);
    }
}
