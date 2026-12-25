using MassTransit;
using MassTransit.EntityFrameworkCoreIntegration;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Events;
using ParkEase.Booking.Domain.Exceptions;
using ParkEase.Booking.Domain.Interfaces;
using ParkEase.Booking.Infrastructure.Data;
using ParkEase.Booking.Infrastructure.Data.Repositories;
using ParkEase.Booking.Infrastructure.Events;
using ParkEase.Booking.Infrastructure.Sagas;

namespace ParkEase.Booking.Tests;

/// <summary>
/// A booking and its messages are saved together or not at all. Uses the real saga, repository and outbox on a
/// throw-away PostgreSQL database; only RabbitMQ and Spot Service are replaced.
/// </summary>
[TestFixture]
public class BookingOutboxTests
{
    /// <summary>Fails right after the booking was updated, as often as asked: the saga itself can then not be saved.</summary>
    private sealed class FailingRepository(BookingRepository inner, Failures failures) : IBookingRepository
    {
        public async Task UpdateAsync(BookingEntity booking, CancellationToken ct = default)
        {
            await inner.UpdateAsync(booking, ct);
            if (failures.Left-- > 0) throw new TimeoutException("the database went away");
        }

        public Task AddAsync(BookingEntity booking, CancellationToken ct = default) => inner.AddAsync(booking, ct);
        public Task<BookingEntity?> GetByIdAsync(Guid id, CancellationToken ct = default) => inner.GetByIdAsync(id, ct);
        public Task<IEnumerable<BookingEntity>> GetByDriverIdAsync(Guid id, CancellationToken ct = default) => inner.GetByDriverIdAsync(id, ct);
        public Task<IEnumerable<BookingEntity>> GetByLotIdAsync(Guid id, CancellationToken ct = default) => inner.GetByLotIdAsync(id, ct);
        public Task<IReadOnlyList<BookingEntity>> GetByLotPagedAsync(Guid id, BookingStatus? s, int p, int size, CancellationToken ct = default) => inner.GetByLotPagedAsync(id, s, p, size, ct);
        public Task<int> CountActiveByVehicleIdAsync(Guid id, CancellationToken ct = default) => inner.CountActiveByVehicleIdAsync(id, ct);
        public Task<int> CountActiveByLotIdAsync(Guid id, CancellationToken ct = default) => inner.CountActiveByLotIdAsync(id, ct);
        public Task<BookingEntity?> GetByIdempotencyKeyAsync(Guid d, string k, CancellationToken ct = default) => inner.GetByIdempotencyKeyAsync(d, k, ct);
        public Task<IReadOnlyList<BookingEntity>> GetPendingCreatedBeforeAsync(DateTime c, int take, CancellationToken ct = default) => inner.GetPendingCreatedBeforeAsync(c, take, ct);
        public Task<IReadOnlyList<BookingEntity>> GetMissedAsync(DateTime n, DateTime u, int take, CancellationToken ct = default) => inner.GetMissedAsync(n, u, take, ct);
    }

    private sealed class Failures { public int Left; }

    private static Task Run(Func<ServiceProvider, Task> test) => TempPostgres.RunAsync(async cs =>
    {
        await using var provider = new ServiceCollection()
            .AddLogging()
            .AddDbContext<BookingDbContext>(o => o.UseNpgsql(cs))
            .AddSingleton<Failures>()
            .AddScoped<BookingRepository>()
            .AddScoped<IBookingRepository, FailingRepository>()
            .AddScoped<ISagaTrigger, MassTransitSagaTrigger>()
            .AddScoped(_ => Mock.Of<ISpotServiceClient>())
            .AddMassTransitTestHarness(x =>
            {
                x.SetTestTimeouts(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(8));
                x.AddHandler((ConsumeContext<BookingCreatedEvent> _) => Task.CompletedTask);
                x.AddHandler((ConsumeContext<BookingConfirmedEvent> _) => Task.CompletedTask);
                x.AddHandler((ConsumeContext<BookingCancelledEvent> _) => Task.CompletedTask);
                x.AddSagaStateMachine<BookingFulfillmentStateMachine, BookingState, BookingSagaDefinition>()
                    .EntityFrameworkRepository(r =>
                    {
                        r.ConcurrencyMode = ConcurrencyMode.Optimistic;
                        r.ExistingDbContext<BookingDbContext>();
                        r.UsePostgres();
                    });
                x.AddBookingOutbox();
            })
            .BuildServiceProvider(true);
        await test(provider);
    });

    private static BookingEntity NewBooking(Guid? vehicleId = null) => BookingEntity.Create(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), vehicleId ?? Guid.NewGuid(), VehicleType.FourWheeler,
        DateTime.UtcNow.AddMinutes(15), 20m, Guid.NewGuid().ToString());

    /// <summary>As BookingService.CreateAsync does it: the command first, then the booking.</summary>
    private static async Task Create(ServiceProvider provider, BookingEntity b)
    {
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISagaTrigger>().SendAsync(new CreateBookingCommand(
            b.BookingId, b.DriverId, b.LotId, b.SpotId, b.VehicleId, b.VehicleType, b.StartTime, b.TotalAmount));
        await scope.ServiceProvider.GetRequiredService<IBookingRepository>().AddAsync(b);
    }

    private static async Task<T> Read<T>(ServiceProvider provider, Func<BookingDbContext, Task<T>> read)
    {
        await using var scope = provider.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<BookingDbContext>());
    }

    private static Task<int> Stored(ServiceProvider provider) => Read(provider, db => db.Set<OutboxMessage>().CountAsync());

    [Test]
    public Task WhileTheBusIsDown_TheCommandWaitsInTheDatabase_AndStartsTheSagaLater() => Run(async provider =>
    {
        var booking = NewBooking();
        await Create(provider, booking);
        Assert.That(await Stored(provider), Is.EqualTo(1));

        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        Assert.That(await harness.Consumed.Any<BookingCreatedEvent>(m => m.Context.Message.BookingId == booking.BookingId), Is.True);
    });

    [Test]
    public Task ARefusedBooking_LeavesNoCommandBehind() => Run(async provider =>
    {
        var vehicle = Guid.NewGuid();
        await Create(provider, NewBooking(vehicle));

        Assert.ThrowsAsync<VehicleAlreadyBookedException>(() => Create(provider, NewBooking(vehicle)));

        Assert.That(await Stored(provider), Is.EqualTo(1), "only the command of the first booking");
    });

    [Test]
    public Task WhenACancelFailsHalfway_TheRetryStillTellsPayment_ExactlyOnce() => Run(async provider =>
    {
        var booking = NewBooking();
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();
        await Create(provider, booking);
        Assert.That(await harness.Consumed.Any<BookingCreatedEvent>(), Is.True);
        await harness.Bus.Publish(new PaymentPaidEvent(booking.BookingId, "pay_1"));
        Assert.That(await harness.Consumed.Any<BookingConfirmedEvent>(), Is.True);

        provider.GetRequiredService<Failures>().Left = 1;
        await using (var scope = provider.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<ISagaTrigger>().SendAsync(
                new CancelBookingCommand(booking.BookingId, "test", CancellationReason.DriverCancelled));

        // Before, the first attempt had already stored "Cancelled", so the retry said nothing and nobody refunded.
        Assert.That(await harness.Consumed.Any<BookingCancelledEvent>(), Is.True);
        await harness.InactivityTask;

        Assert.Multiple(async () =>
        {
            Assert.That(harness.Consumed.Select<BookingCancelledEvent>().Count(), Is.EqualTo(1));
            Assert.That((await Read(provider, db => db.Bookings.SingleAsync())).Status, Is.EqualTo(BookingStatus.Cancelled));
        });
    });
}
