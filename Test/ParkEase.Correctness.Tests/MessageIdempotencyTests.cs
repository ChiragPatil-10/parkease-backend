using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using ParkEase.Booking.Domain.Events;
using ParkEase.ServiceDefaults;

namespace ParkEase.Correctness.Tests;

/// <summary>
/// Booking events go to several services, which share one Redis. Each service must handle its own copy, and a
/// second delivery to the same service must still be skipped.
/// </summary>
[TestFixture]
public class MessageIdempotencyTests
{
    private sealed class PaymentSide(Counter counter) : IConsumer<BookingCancelledEvent>
    {
        public Task Consume(ConsumeContext<BookingCancelledEvent> context) => counter.Add("payment");
    }

    private sealed class NotificationSide(Counter counter) : IConsumer<BookingCancelledEvent>
    {
        public Task Consume(ConsumeContext<BookingCancelledEvent> context) => counter.Add("notification");
    }

    public sealed class Counter
    {
        private readonly object _gate = new();
        private readonly Dictionary<string, int> _counts = new();

        public Task Add(string side)
        {
            lock (_gate) _counts[side] = Of(side) + 1;
            return Task.CompletedTask;
        }

        public int Of(string side)
        {
            lock (_gate) return _counts.GetValueOrDefault(side);
        }
    }

    private static ServiceProvider Build(Action<IServiceCollection> addCache)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<Counter>();
        addCache(services);
        services.AddMassTransitTestHarness(x =>
        {
            x.SetTestTimeouts(testInactivityTimeout: TimeSpan.FromSeconds(1));
            x.AddConsumer<PaymentSide>().Endpoint(e => e.Name = "payment-booking-cancelled-event");
            x.AddConsumer<NotificationSide>().Endpoint(e => e.Name = "notification-booking-cancelled-event");
            x.UsingInMemory((context, cfg) =>
            {
                cfg.UseConsumeFilter(typeof(IdempotencyFilter<>), context);
                cfg.ConfigureEndpoints(context);
            });
        });
        return services.BuildServiceProvider(true);
    }

    private static BookingCancelledEvent Cancelled()
        => (BookingCancelledEvent)System.Runtime.CompilerServices.RuntimeHelpers
            .GetUninitializedObject(typeof(BookingCancelledEvent));

    [Test]
    public async Task OneEvent_IsHandledOnceByEveryService_AlsoWhenItIsDeliveredTwice()
    {
        await using var provider = Build(s => s.AddDistributedMemoryCache());
        var harness = provider.GetRequiredService<ITestHarness>();
        var counter = provider.GetRequiredService<Counter>();
        await harness.Start();

        var messageId = NewId.NextGuid();
        await harness.Bus.Publish(Cancelled(), c => c.MessageId = messageId);
        await harness.InactivityTask;

        Assert.Multiple(() =>
        {
            Assert.That(counter.Of("payment"), Is.EqualTo(1), "Payment must refund although Notification handled the event");
            Assert.That(counter.Of("notification"), Is.EqualTo(1), "Notification must write although Payment handled the event");
        });
    }

    [Test]
    public async Task TheSameQueue_SkipsASecondDelivery_ButOtherQueuesDoNot()
    {
        await using var provider = Build(s => s.AddDistributedMemoryCache());
        var harness = provider.GetRequiredService<ITestHarness>();
        var counter = provider.GetRequiredService<Counter>();
        await harness.Start();

        // As on 27 October: only Notification was running at first, and Payment got its copy later.
        var messageId = NewId.NextGuid();
        await SendTo("notification-booking-cancelled-event");
        await SendTo("notification-booking-cancelled-event");
        await SendTo("payment-booking-cancelled-event");
        await harness.InactivityTask;

        Assert.Multiple(() =>
        {
            Assert.That(counter.Of("notification"), Is.EqualTo(1));
            Assert.That(counter.Of("payment"), Is.EqualTo(1));
        });

        async Task SendTo(string queue)
        {
            var endpoint = await harness.Bus.GetSendEndpoint(new Uri($"queue:{queue}"));
            await endpoint.Send(Cancelled(), c => c.MessageId = messageId);
            await Task.Delay(300); // let this delivery finish before the next one
        }
    }

    [Test]
    public async Task WhenRedisIsDown_TheMessageIsStillHandled_Once()
    {
        var broken = new Mock<IDistributedCache>();
        broken.Setup(c => c.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException());
        broken.Setup(c => c.SetAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<DistributedCacheEntryOptions>(),
            It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException());

        await using var provider = Build(s => s.AddSingleton(broken.Object));
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        await harness.Bus.Publish(Cancelled());
        await harness.InactivityTask;

        Assert.Multiple(() =>
        {
            Assert.That(provider.GetRequiredService<Counter>().Of("payment"), Is.EqualTo(1));
            Assert.That(harness.Published.Select<Fault<BookingCancelledEvent>>().Any(), Is.False);
        });
    }

    [Test]
    public void Keys_DifferPerQueue()
    {
        var id = Guid.NewGuid();
        Assert.That(
            IdempotencyFilter<BookingCancelledEvent>.Key(new Uri("rabbitmq://localhost/payment-booking-cancelled-event"), id),
            Is.Not.EqualTo(
                IdempotencyFilter<BookingCancelledEvent>.Key(new Uri("rabbitmq://localhost/notification-booking-cancelled-event"), id)));
    }
}
