using MassTransit;
using MassTransit.EntityFrameworkCoreIntegration;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Domain.Events;
using ParkEase.Payment.Application.Interfaces;
using ParkEase.Payment.Domain.Entities;
using ParkEase.Payment.Domain.Enums;
using ParkEase.Payment.Domain.Events;
using ParkEase.Payment.Infrastructure.Consumers;
using ParkEase.Payment.Infrastructure.Events;
using ParkEase.Payment.Infrastructure.Persistence;
using ParkEase.Payment.Infrastructure.Persistence.Repositories;
using ParkEase.Payment.Infrastructure.Services;

namespace ParkEase.Payment.Tests;

/// <summary>
/// The payment and its "paid" message are saved together or not at all (PD-11, BE-030). Uses the real outbox and
/// the real repository on a throw-away PostgreSQL database; only RabbitMQ is replaced by the test bus.
/// </summary>
[TestFixture]
public class PaymentOutboxTests
{
    private static async Task Run(Func<ServiceProvider, Task> test) =>
        await PaymentMigrationTests.WithTempDatabase(async cs =>
        {
            await using var provider = new ServiceCollection()
                .AddLogging()
                .AddDbContext<PaymentDbContext>(o => o.UseNpgsql(cs,
                    n => n.MigrationsAssembly(typeof(PaymentDbContext).Assembly.FullName)))
                .AddScoped<IPaymentRepository, PaymentRepository>()
                .AddSingleton<IPaymentGatewayClient, FakeGateway>()
                .AddScoped<IEventPublisher, RabbitMqEventPublisher>()
                .AddScoped<IPaymentSettlementService, PaymentSettlementService>()
                .AddMassTransitTestHarness(x =>
                {
                    x.AddConsumer<BookingCreatedEventConsumer>();
                    x.AddConsumer<BookingCancelledEventConsumer>();
                    x.SetTestTimeouts(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(10));
                    x.AddHandler((ConsumeContext<PaymentPaidEvent> _) => Task.CompletedTask);
                    x.AddHandler((ConsumeContext<PaymentCapturedEvent> _) => Task.CompletedTask);
                    x.AddHandler((ConsumeContext<PaymentRefundedEvent> _) => Task.CompletedTask);
                    x.AddPaymentOutbox();
                })
                .BuildServiceProvider(true);

            await using (var scope = provider.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<PaymentDbContext>().Database.MigrateAsync();

            await test(provider);
        });

    private static async Task<PaymentEntity> Seed(ServiceProvider provider, bool paid = false)
    {
        var payment = PaymentEntity.Create(Guid.NewGuid(), Guid.NewGuid(), 25m, "order_1");
        if (paid) payment.MarkPaid("pay_1");
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IPaymentRepository>().AddAsync(payment);
        return payment;
    }

    /// <summary>One request, as the verify endpoint and the webhook do it.</summary>
    private static async Task Confirm(ServiceProvider provider, Guid bookingId, Func<Task>? beforeSaving = null)
    {
        await using var scope = provider.CreateAsyncScope();
        var payment = await scope.ServiceProvider.GetRequiredService<IPaymentRepository>().GetByBookingIdAsync(bookingId);
        if (beforeSaving is not null) await beforeSaving();
        await scope.ServiceProvider.GetRequiredService<IPaymentSettlementService>().ConfirmAsync(payment!, "pay_1");
    }

    private static async Task<List<string>> Stored(ServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PaymentDbContext>()
            .Set<OutboxMessage>().Select(m => m.MessageType).ToListAsync();
    }

    [Test]
    public Task WhileTheBusIsDown_ThePaidMessageWaitsInTheDatabase_AndIsSentLater() => Run(async provider =>
    {
        var payment = await Seed(provider);

        await Confirm(provider, payment.BookingId); // the bus has not been started

        var stored = await Stored(provider);
        Assert.That(stored, Has.Count.EqualTo(2));
        Assert.That(stored, Has.Some.Contains(nameof(PaymentPaidEvent)));

        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        Assert.That(await harness.Consumed.Any<PaymentPaidEvent>(m => m.Context.Message.BookingId == payment.BookingId), Is.True);
        Assert.That(await harness.Consumed.Any<PaymentCapturedEvent>(), Is.True);
    });

    [Test]
    public Task WhenThePaymentCannotBeSaved_NoMessageIsStored() => Run(async provider =>
    {
        var payment = await Seed(provider);

        // Another request (the webhook) saves the same payment in between.
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            Confirm(provider, payment.BookingId, beforeSaving: () => Confirm(provider, payment.BookingId)));

        Assert.That(await Stored(provider), Has.Count.EqualTo(2), "only the messages of the request that won");
    });

    [Test]
    public Task AReplay_StoresThePaidMessageAgain() => Run(async provider =>
    {
        var payment = await Seed(provider, paid: true);

        await Confirm(provider, payment.BookingId);

        Assert.That(await Stored(provider), Has.Count.EqualTo(1).And.Some.Contains(nameof(PaymentPaidEvent)));
    });

    [Test]
    public Task AConsumer_SavesTheRefundAndItsMessageTogether() => Run(async provider =>
    {
        var payment = await Seed(provider, paid: true);
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        await harness.Bus.Publish(new BookingCancelledEvent(payment.BookingId, "test", DateTime.UtcNow));

        Assert.That(await harness.Consumed.Any<PaymentRefundedEvent>(), Is.True);
        await using var scope = provider.CreateAsyncScope();
        var saved = await scope.ServiceProvider.GetRequiredService<IPaymentRepository>().GetByBookingIdAsync(payment.BookingId);
        Assert.That(saved!.Status, Is.EqualTo(PaymentStatus.Refunded));
    });
}
