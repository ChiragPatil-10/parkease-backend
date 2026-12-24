using Grpc.Core;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Events;
using ParkEase.Booking.Domain.Interfaces;
using ParkEase.Booking.Infrastructure.Sagas;

namespace ParkEase.Correctness.Tests;

/// <summary>
/// The booking-guarded spot release in the saga: a failed or timed-out Reserve is followed by a guarded
/// release, releases are retried and then given up on without faulting the saga, "not held" counts as
/// done, and a booking can never free a spot another booking holds. A small fake Spot with a real
/// holder keeps these honest (the mocks elsewhere cannot tell whose spot it is).
/// </summary>
[TestFixture]
public class BookingSagaSpotReleaseTests
{
    private static readonly Guid DriverId = Guid.NewGuid();
    private static readonly Guid LotId    = Guid.NewGuid();
    private static readonly Guid SpotId   = Guid.NewGuid();

    /// <summary>One spot, with the same holder rules as Spot's service.</summary>
    private sealed class FakeSpot : ISpotServiceClient
    {
        public bool  Reserved { get; set; }
        public Guid? Holder   { get; set; }

        /// <summary>Reserve commits, then fails: a timeout where Spot still finished the work.</summary>
        public bool ReserveCommitsThenFails { get; set; }
        /// <summary>Reserve fails and commits nothing.</summary>
        public bool ReserveFails { get; set; }
        /// <summary>The first N release calls fail with a transient error.</summary>
        public int  ReleaseFailuresLeft { get; set; }
        public bool ReleaseAlwaysFails  { get; set; }

        public List<(Guid BookingId, Guid ActorId)> ReleaseCalls { get; } = new();
        public List<Guid> ReserveCalls { get; } = new();

        public Task<SpotDto> ReserveAsync(Guid spotId, Guid actorId, Guid bookingId, CancellationToken ct = default)
        {
            ReserveCalls.Add(bookingId);
            if (ReserveFails)
                throw new RpcException(new Status(StatusCode.DeadlineExceeded, "deadline"));
            if (Reserved && Holder != bookingId)
                throw new InvalidOperationException("Spot can only be reserved from Available status.");

            Reserved = true;
            Holder   = bookingId;
            if (ReserveCommitsThenFails)
                throw new RpcException(new Status(StatusCode.DeadlineExceeded, "deadline"));
            return Task.FromResult((SpotDto)null!);
        }

        public Task<SpotDto> OccupyAsync(Guid spotId, Guid actorId, Guid bookingId, CancellationToken ct = default)
            => Task.FromResult((SpotDto)null!);

        public Task<SpotDto> ReleaseAsync(Guid spotId, Guid actorId, Guid bookingId, CancellationToken ct = default)
        {
            ReleaseCalls.Add((bookingId, actorId));
            if (ReleaseAlwaysFails || ReleaseFailuresLeft > 0)
            {
                if (ReleaseFailuresLeft > 0) ReleaseFailuresLeft--;
                throw new RpcException(new Status(StatusCode.Unavailable, "spot service down"));
            }

            if (!Reserved) return Task.FromResult((SpotDto)null!);                 // already available: plain success
            if (Holder.HasValue && Holder != bookingId)
                throw new SpotNotHeldException(spotId, bookingId);                 // someone else's spot

            Reserved = false;
            Holder   = null;
            return Task.FromResult((SpotDto)null!);
        }

        public Task<SpotDto?> GetSpotAsync(Guid spotId, CancellationToken ct = default)
            => Task.FromResult<SpotDto?>(null);
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = new();
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(Entries);
        public void Dispose() { }

        private sealed class CapturingLogger : ILogger
        {
            private readonly List<(LogLevel, string)> _entries;
            public CapturingLogger(List<(LogLevel, string)> entries) => _entries = entries;
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                lock (_entries) _entries.Add((logLevel, formatter(state, exception)));
            }
        }
    }

    private FakeSpot                _spot     = null!;
    private CapturingLoggerProvider _logs     = null!;
    private ServiceProvider         _provider = null!;
    private ITestHarness            _harness  = null!;
    private BookingEntity           _booking  = null!;

    private ISagaStateMachineTestHarness<BookingFulfillmentStateMachine, BookingState> Saga =>
        _harness.GetSagaStateMachineHarness<BookingFulfillmentStateMachine, BookingState>();

    [SetUp]
    public async Task SetUp()
    {
        _spot = new FakeSpot();
        _logs = new CapturingLoggerProvider();
        _booking = BookingEntity.Create(DriverId, LotId, SpotId, Guid.NewGuid(), VehicleType.FourWheeler,
            DateTime.UtcNow.AddMinutes(15), 20m, "saga-release-key");

        var repo = new Mock<IBookingRepository>();
        repo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => _booking);

        _provider = new ServiceCollection()
            .AddLogging(b => b.AddProvider(_logs))
            .AddSingleton(new SpotReleaseRetryPolicy { Delays = new[] { TimeSpan.Zero, TimeSpan.Zero } })
            .AddScoped<ISpotServiceClient>(_ => _spot)
            .AddScoped(_ => Mock.Of<ILotServiceClient>())
            .AddScoped(_ => repo.Object)
            .AddScoped(_ => Mock.Of<Booking.Application.Interfaces.IEventPublisher>())
            .AddMassTransitTestHarness(x =>
                x.AddSagaStateMachine<BookingFulfillmentStateMachine, BookingState>().InMemoryRepository())
            .BuildServiceProvider(true);

        _harness = _provider.GetRequiredService<ITestHarness>();
        await _harness.Start();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _harness.Stop();
        await _provider.DisposeAsync();
        _logs.Dispose();
    }

    private CreateBookingCommand Create() => new(
        _booking.BookingId, DriverId, LotId, SpotId, Guid.NewGuid(), VehicleType.FourWheeler, DateTime.UtcNow, 20m);

    private async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
            await Task.Delay(25);
    }

    // NotExists is true before the saga row has even been created, so first wait for the cancel to land;
    // the saga row is only removed after its activity (including the release attempts) has returned.
    private async Task SagaFinishes()
    {
        await WaitUntil(() => _booking.Status == BookingStatus.Cancelled);
        Assert.That(await Saga.NotExists(_booking.BookingId, TimeSpan.FromSeconds(10)), Is.Null, "saga should finish");
    }

    private async Task GetToPaymentPending()
    {
        await _harness.Bus.Publish(Create());
        Assert.That(await Saga.Exists(_booking.BookingId, x => x.PaymentPending, TimeSpan.FromSeconds(10)), Is.Not.Null);
    }

    // ── No-show (PD-09) ──────────────────────────────────────────────────────

    private async Task GetToConfirmed()
    {
        await GetToPaymentPending();
        await _harness.Bus.Publish(new PaymentPaidEvent(_booking.BookingId, "pay_test"));
        Assert.That(await Saga.Exists(_booking.BookingId, x => x.Confirmed, TimeSpan.FromSeconds(10)), Is.Not.Null);
    }

    [Test]
    public async Task NoShow_EndsTheBooking_FreesTheSpot_AndTellsTheDriver_WithoutACancellation()
    {
        await GetToConfirmed();

        await _harness.Bus.Publish(new MarkNoShowCommand(_booking.BookingId));

        Assert.That(await Saga.NotExists(_booking.BookingId, TimeSpan.FromSeconds(10)), Is.Null, "saga should finish");
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.NoShow));
            Assert.That(_spot.Reserved, Is.False);
            Assert.That(_harness.Published.Select<BookingNoShowEvent>().Count(), Is.EqualTo(1));
            Assert.That(_harness.Published.Select<BookingCancelledEvent>().Any(), Is.False, "a cancellation would refund the payment");
        });
    }

    [Test]
    public async Task NoShow_ForADriverWhoJustCheckedIn_ChangesNothing()
    {
        await GetToConfirmed();
        _booking.CheckIn();

        await _harness.Bus.Publish(new MarkNoShowCommand(_booking.BookingId));
        Assert.That(await Saga.Consumed.Any<MarkNoShowCommand>(), Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.CheckedIn));
            Assert.That(_spot.Reserved, Is.True);
        });
        // The check-out must still work afterwards.
        await _harness.Bus.Publish(new CheckOutBookingCommand(_booking.BookingId, 20m));
        await WaitUntil(() => _booking.Status == BookingStatus.Completed);
        Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Completed));
    }

    [Test]
    public async Task NoShow_WithoutASaga_StillEndsTheBookingAndFreesTheSpot()
    {
        _booking.Confirm();
        _spot.Reserved = true;
        _spot.Holder   = _booking.BookingId;

        await _harness.Bus.Publish(new MarkNoShowCommand(_booking.BookingId));
        await WaitUntil(() => !_spot.Reserved);

        Assert.That((_booking.Status, _spot.Reserved), Is.EqualTo((BookingStatus.NoShow, false)));
    }

    private void AgeBooking() =>
        typeof(BookingEntity).GetProperty(nameof(BookingEntity.CreatedAt))!.SetValue(_booking, DateTime.UtcNow.AddMinutes(-5));

    // ── Reserve fails or times out ───────────────────────────────────────────

    [Test]
    public async Task ReserveTimeout_ThatDidNotCommit_CancelsTheBooking_AndSendsAGuardedRelease()
    {
        _spot.ReserveFails = true;

        await _harness.Bus.Publish(Create());
        await SagaFinishes();

        Assert.Multiple(() =>
        {
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled));
            Assert.That(_booking.CancelReason, Is.EqualTo(CancellationReason.SpotUnavailable));
            Assert.That(_spot.ReleaseCalls, Is.EqualTo(new[] { (_booking.BookingId, DriverId) }),
                "one release, carrying this booking's id");
            Assert.That(_spot.Reserved, Is.False);
        });
    }

    [Test]
    public async Task ReserveTimeout_ThatStillCommitted_DoesNotLeaveTheSpotReserved()
    {
        // The scenario of the bug: Spot reserved the spot, the reply never made it back.
        _spot.ReserveCommitsThenFails = true;

        await _harness.Bus.Publish(Create());
        await SagaFinishes();

        Assert.Multiple(() =>
        {
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled));
            Assert.That(_spot.Reserved, Is.False, "the spot this booking reserved must be freed");
            Assert.That(_spot.Holder, Is.Null);
        });
    }

    [Test]
    public async Task ReserveFailing_BecauseAnotherBookingHoldsTheSpot_DoesNotFreeThatBookingsSpot()
    {
        var other = Guid.NewGuid();
        _spot.Reserved = true;
        _spot.Holder   = other;

        await _harness.Bus.Publish(Create());
        await SagaFinishes();

        Assert.Multiple(() =>
        {
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled));
            Assert.That(_spot.ReleaseCalls.Select(c => c.BookingId), Is.EqualTo(new[] { _booking.BookingId }),
                "the release is attempted but guarded by this booking's id");
            Assert.That(_spot.Reserved, Is.True, "the other booking's spot stays reserved");
            Assert.That(_spot.Holder, Is.EqualTo(other));
        });
    }

    // ── Retry ────────────────────────────────────────────────────────────────

    [Test]
    public async Task ATransientReleaseError_IsRetried_UntilItSucceeds()
    {
        _spot.ReserveCommitsThenFails = true;
        _spot.ReleaseFailuresLeft     = 2;

        await _harness.Bus.Publish(Create());
        await SagaFinishes();

        Assert.Multiple(() =>
        {
            Assert.That(_spot.ReleaseCalls, Has.Count.EqualTo(3), "two failures, then the third attempt works");
            Assert.That(_spot.Reserved, Is.False);
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled));
            Assert.That(_logs.Entries.Any(e => e.Level == LogLevel.Error && e.Message.Contains("releasing spot")), Is.False,
                "a release that finally succeeded is not an error");
        });
    }

    [Test]
    public async Task AReleaseThatKeepsFailing_IsLoggedAtError_WithBookingAndSpot_AndNeverFaultsTheSaga()
    {
        await GetToPaymentPending();
        _spot.ReleaseAlwaysFails = true;

        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "changed my mind", CancellationReason.DriverCancelled));
        await SagaFinishes();

        Assert.Multiple(() =>
        {
            Assert.That(_spot.ReleaseCalls, Has.Count.EqualTo(3), "3 attempts, then it gives up");
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled), "the cancel still completes");
            Assert.That(_harness.Published.Select<Fault<CancelBookingCommand>>().Any(), Is.False);
            var error = _logs.Entries.FirstOrDefault(e => e.Level == LogLevel.Error && e.Message.Contains("releasing spot"));
            Assert.That(error.Message, Is.Not.Null);
            Assert.That(error.Message, Does.Contain(_booking.BookingId.ToString()).And.Contain(SpotId.ToString()));
        });
    }

    [Test]
    public async Task NotHeld_IsTreatedAsDone_NoRetry_NoError()
    {
        await GetToPaymentPending();
        // The spot was freed and taken by another booking after this booking's hold ended.
        _spot.Holder = Guid.NewGuid();

        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "x", CancellationReason.DriverCancelled));
        await SagaFinishes();

        Assert.Multiple(() =>
        {
            Assert.That(_spot.ReleaseCalls, Has.Count.EqualTo(1), "not held is final, nothing to retry");
            Assert.That(_logs.Entries.Any(e => e.Level == LogLevel.Error), Is.False);
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled));
        });
    }

    [Test]
    public async Task ACancel_WhileAnotherBookingHoldsTheSpot_DoesNotFreeIt()
    {
        await GetToPaymentPending();
        var other = Guid.NewGuid();
        _spot.Holder = other; // this booking's hold was replaced by another booking's

        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "x", CancellationReason.DriverCancelled));
        await SagaFinishes();

        Assert.Multiple(() =>
        {
            Assert.That(_spot.Reserved, Is.True);
            Assert.That(_spot.Holder, Is.EqualTo(other));
        });
    }

    [Test]
    public async Task AlreadyAvailable_IsAPlainSuccess_NoRetry()
    {
        await GetToPaymentPending();
        _spot.Reserved = false;
        _spot.Holder   = null;

        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "x", CancellationReason.DriverCancelled));
        await SagaFinishes();

        Assert.That(_spot.ReleaseCalls, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task TheCancelRelease_CarriesTheBookingId()
    {
        await GetToPaymentPending();
        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "x", CancellationReason.DriverCancelled));
        await SagaFinishes();
        Assert.That(_spot.ReleaseCalls.Select(c => c.BookingId), Is.All.EqualTo(_booking.BookingId));
    }

    // ── Saga row gone (the old "deliberately not released" paths) ─────────────

    [Test]
    public async Task CancelWithNoSaga_FreesASpotThisBookingHolds()
    {
        AgeBooking();
        _spot.Reserved = true;
        _spot.Holder   = _booking.BookingId;

        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "Payment was not received in time.", CancellationReason.PaymentTimeout));
        await WaitUntil(() => !_spot.Reserved);

        Assert.Multiple(() =>
        {
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled));
            Assert.That(_spot.Reserved, Is.False);
            Assert.That(_spot.ReleaseCalls, Is.EqualTo(new[] { (_booking.BookingId, DriverId) }));
        });
    }

    [Test]
    public async Task CancelWithNoSaga_LeavesASpotAnotherBookingHolds()
    {
        AgeBooking();
        var other = Guid.NewGuid();
        _spot.Reserved = true;
        _spot.Holder   = other;

        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "Payment was not received in time.", CancellationReason.PaymentTimeout));
        await WaitUntil(() => _booking.Status == BookingStatus.Cancelled && _spot.ReleaseCalls.Count > 0);

        Assert.Multiple(() =>
        {
            Assert.That(_spot.Reserved, Is.True);
            Assert.That(_spot.Holder, Is.EqualTo(other));
        });
    }

    [Test]
    public async Task CancelWithNoSaga_OnAFreeSpot_IsAHarmlessNoOp()
    {
        AgeBooking();

        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "Payment was not received in time.", CancellationReason.PaymentTimeout));
        await WaitUntil(() => _spot.ReleaseCalls.Count > 0);

        Assert.Multiple(() =>
        {
            Assert.That(_spot.Reserved, Is.False);
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled));
        });
    }

    [Test]
    public async Task ALateSpotReserved_ForACancelledBooking_FreesTheSpotItHolds()
    {
        _booking.Cancel("cancelled earlier", CancellationReason.DriverCancelled);
        _spot.Reserved = true;
        _spot.Holder   = _booking.BookingId;

        await _harness.Bus.Publish(new SpotReservedEvent(_booking.BookingId, SpotId, LotId));
        await WaitUntil(() => !_spot.Reserved);

        Assert.That(_spot.Reserved, Is.False);
    }

    [Test]
    public async Task ALateSpotReserved_ForALiveBooking_ReleasesNothing()
    {
        _spot.Reserved = true;
        _spot.Holder   = _booking.BookingId; // still Pending: a live booking keeps its spot

        await _harness.Bus.Publish(new SpotReservedEvent(_booking.BookingId, SpotId, LotId));
        await Task.Delay(600);

        Assert.Multiple(() =>
        {
            Assert.That(_spot.ReleaseCalls, Is.Empty);
            Assert.That(_spot.Reserved, Is.True);
        });
    }
}
