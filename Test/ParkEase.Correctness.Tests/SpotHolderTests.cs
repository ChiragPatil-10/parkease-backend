using AutoMapper;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.Spot.Application.DTOs;
using ParkEase.Spot.Application.Interfaces;
using ParkEase.Spot.Application.Mappings;
using ParkEase.Spot.Application.Services;
using ParkEase.Spot.Domain.Entities;
using ParkEase.Spot.Domain.Enums;
using ParkEase.Spot.Domain.Events;
using ParkEase.Spot.Domain.Interfaces;

namespace ParkEase.Correctness.Tests;

/// <summary>
/// A spot records which booking holds it (reserved_by_booking_id, reserved_at). Reserve is idempotent for
/// the same booking, Release only frees a spot the calling booking holds, and the work after a committed
/// status change survives an already-cancelled request token.
/// </summary>
[TestFixture]
public class SpotHolderTests
{
    private static readonly Guid LotId = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();
    private const int TotalSpots = 5;

    private sealed class FakeLotClient : ILotServiceClient
    {
        public int Available { get; private set; } = TotalSpots;
        public int Decrements { get; private set; }
        public int Increments { get; private set; }
        public List<bool> TokenCancelledAtCall { get; } = new();

        public Task<LotDto?> GetLotAsync(Guid lotId, CancellationToken ct = default) =>
            Task.FromResult<LotDto?>(null);

        public Task DecrementAvailableAsync(Guid lotId, CancellationToken ct = default)
        {
            Decrements++;
            TokenCancelledAtCall.Add(ct.IsCancellationRequested);
            ct.ThrowIfCancellationRequested();
            if (Available <= 0) throw new InvalidOperationException("No available spots.");
            Available--;
            return Task.CompletedTask;
        }

        public Task IncrementAvailableAsync(Guid lotId, CancellationToken ct = default)
        {
            Increments++;
            TokenCancelledAtCall.Add(ct.IsCancellationRequested);
            ct.ThrowIfCancellationRequested();
            if (Available >= TotalSpots) throw new InvalidOperationException("Available spots already at maximum.");
            Available++;
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingEvents : IEventPublisher
    {
        public List<(string Type, bool TokenCancelled)> Published { get; } = new();

        public Task PublishAsync<T>(T domainEvent, CancellationToken ct = default) where T : IDomainEvent
        {
            Published.Add((typeof(T).Name, ct.IsCancellationRequested));
            ct.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }
    }

    private FakeLotClient   _lot    = null!;
    private RecordingEvents _events = null!;
    private Mock<IAuditLogRepository> _audit = null!;
    private List<bool>      _auditTokenCancelled = null!;
    private ParkingSpot     _spot   = null!;
    private SpotService     _service = null!;

    [SetUp]
    public void SetUp()
    {
        _lot    = new FakeLotClient();
        _events = new RecordingEvents();
        _auditTokenCancelled = new List<bool>();
        _spot   = ParkingSpot.Create(LotId, Guid.NewGuid(), "A1", 1, SpotType.Standard,
            VehicleType.FourWheeler, false, false, 20m);

        _audit = new Mock<IAuditLogRepository>();
        _audit.Setup(a => a.AddAsync(It.IsAny<SpotAuditLog>(), It.IsAny<CancellationToken>()))
              .Callback<SpotAuditLog, CancellationToken>((_, ct) => _auditTokenCancelled.Add(ct.IsCancellationRequested))
              .Returns<SpotAuditLog, CancellationToken>((_, ct) => { ct.ThrowIfCancellationRequested(); return Task.CompletedTask; });

        var repo = new Mock<ISpotRepository>();
        repo.Setup(r => r.GetByIdAsync(_spot.SpotId, It.IsAny<CancellationToken>())).ReturnsAsync(_spot);

        var mapper = new MapperConfiguration(
            cfg => cfg.AddProfile<SpotProfile>(), NullLoggerFactory.Instance).CreateMapper();

        _service = new SpotService(
            repo.Object, _audit.Object, _lot, Mock.Of<IDistributedCache>(),
            _events, mapper, NullLogger<SpotService>.Instance);
    }

    private static CancellationToken CancelledToken()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        return cts.Token;
    }

    // ── Reserve ──────────────────────────────────────────────────────────────

    [Test]
    public async Task Reserve_StoresTheBookingIdAndReservedAt()
    {
        var booking = Guid.NewGuid();
        var before  = DateTime.UtcNow.AddSeconds(-1);

        await _service.ReserveAsync(_spot.SpotId, Actor, booking, null);

        Assert.Multiple(() =>
        {
            Assert.That(_spot.Status, Is.EqualTo(SpotStatus.Reserved));
            Assert.That(_spot.ReservedByBookingId, Is.EqualTo(booking));
            Assert.That(_spot.ReservedAt, Is.Not.Null.And.GreaterThan(before).And.LessThanOrEqualTo(DateTime.UtcNow));
        });
    }

    [Test]
    public async Task Reserve_SameBookingTwice_IsAnIdempotentSuccess_AndDecrementsTheLotOnce()
    {
        var booking = Guid.NewGuid();
        await _service.ReserveAsync(_spot.SpotId, Actor, booking, null);
        var reservedAt = _spot.ReservedAt;

        var second = await _service.ReserveAsync(_spot.SpotId, Actor, booking, null);

        Assert.Multiple(() =>
        {
            Assert.That(second.Status, Is.EqualTo(nameof(SpotStatus.Reserved)));
            Assert.That(_spot.ReservedByBookingId, Is.EqualTo(booking));
            Assert.That(_spot.ReservedAt, Is.EqualTo(reservedAt), "a retry must not move the hold time");
            Assert.That(_lot.Decrements, Is.EqualTo(1));
            Assert.That(_events.Published.Count(e => e.Type == nameof(SpotReservedEvent)), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Reserve_ByAnotherBooking_OnAReservedSpot_Fails_AndKeepsTheHolder()
    {
        var first = Guid.NewGuid();
        await _service.ReserveAsync(_spot.SpotId, Actor, first, null);

        Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.ReserveAsync(_spot.SpotId, Actor, Guid.NewGuid(), null));

        Assert.Multiple(() =>
        {
            Assert.That(_spot.ReservedByBookingId, Is.EqualTo(first));
            Assert.That(_lot.Decrements, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Reserve_ByAnotherBooking_OnAnOccupiedSpot_Fails_AndSameBookingCannotReserveItAgain()
    {
        var first = Guid.NewGuid();
        await _service.ReserveAsync(_spot.SpotId, Actor, first, null);
        await _service.OccupyAsync(_spot.SpotId, Actor, null, null);

        Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.ReserveAsync(_spot.SpotId, Actor, Guid.NewGuid(), null));
        Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.ReserveAsync(_spot.SpotId, Actor, first, null),
            "only Reserved is idempotent for the same booking; an Occupied spot is not reserved again");
        Assert.That(_spot.ReservedByBookingId, Is.EqualTo(first));
    }

    [Test]
    public async Task Reserve_WithoutABookingId_IsTheLegacyBehaviour_NoHolderRecorded()
    {
        await _service.ReserveAsync(_spot.SpotId, Actor, null, null);

        Assert.Multiple(() =>
        {
            Assert.That(_spot.Status, Is.EqualTo(SpotStatus.Reserved));
            Assert.That(_spot.ReservedByBookingId, Is.Null);
        });
        Assert.ThrowsAsync<InvalidOperationException>(() => _service.ReserveAsync(_spot.SpotId, Actor, null, null),
            "with no booking id there is nothing to match, so a second reserve still fails");
    }

    [Test]
    public async Task Occupy_KeepsTheHolder()
    {
        var booking = Guid.NewGuid();
        await _service.ReserveAsync(_spot.SpotId, Actor, booking, null);

        await _service.OccupyAsync(_spot.SpotId, Actor, null, null);

        Assert.Multiple(() =>
        {
            Assert.That(_spot.Status, Is.EqualTo(SpotStatus.Occupied));
            Assert.That(_spot.ReservedByBookingId, Is.EqualTo(booking));
            Assert.That(_spot.ReservedAt, Is.Not.Null);
        });
    }

    [Test]
    public async Task Occupy_ByAnotherBooking_IsRefused_AndChangesNothing()
    {
        var holder = Guid.NewGuid();
        await _service.ReserveAsync(_spot.SpotId, Actor, holder, null);

        Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.OccupyAsync(_spot.SpotId, Actor, Guid.NewGuid(), null));

        Assert.Multiple(() =>
        {
            Assert.That(_spot.Status, Is.EqualTo(SpotStatus.Reserved));
            Assert.That(_spot.ReservedByBookingId, Is.EqualTo(holder));
            Assert.That(_events.Published.Any(e => e.Type == nameof(SpotOccupiedEvent)), Is.False);
        });
        await _service.OccupyAsync(_spot.SpotId, Actor, holder, null);
        Assert.That(_spot.Status, Is.EqualTo(SpotStatus.Occupied), "the real holder can still check in");
    }

    [Test]
    public async Task Occupy_SameBookingTwice_IsAnIdempotentSuccess_PublishedOnce()
    {
        var holder = Guid.NewGuid();
        await _service.ReserveAsync(_spot.SpotId, Actor, holder, null);

        await _service.OccupyAsync(_spot.SpotId, Actor, holder, null);
        await _service.OccupyAsync(_spot.SpotId, Actor, holder, null);

        Assert.That(_events.Published.Count(e => e.Type == nameof(SpotOccupiedEvent)), Is.EqualTo(1));
    }

    [Test]
    public async Task Occupy_OfALegacyReservationWithoutAHolder_StillWorks()
    {
        await _service.ReserveAsync(_spot.SpotId, Actor, null, null);

        await _service.OccupyAsync(_spot.SpotId, Actor, Guid.NewGuid(), null);

        Assert.That(_spot.Status, Is.EqualTo(SpotStatus.Occupied));
    }

    // ── Release ──────────────────────────────────────────────────────────────

    [Test]
    public async Task Release_WithTheWrongBookingId_IsANoOp_NotHeld_AndDoesNotChangeTheLotCount()
    {
        var holder = Guid.NewGuid();
        await _service.ReserveAsync(_spot.SpotId, Actor, holder, null);

        var result = await _service.ReleaseAsync(_spot.SpotId, Actor, Guid.NewGuid(), null);

        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(SpotReleaseOutcome.NotHeld));
            Assert.That(_spot.Status, Is.EqualTo(SpotStatus.Reserved));
            Assert.That(_spot.ReservedByBookingId, Is.EqualTo(holder));
            Assert.That(_lot.Increments, Is.EqualTo(0));
            Assert.That(_lot.Available, Is.EqualTo(TotalSpots - 1));
            Assert.That(_events.Published.Any(e => e.Type == nameof(SpotReleasedEvent)), Is.False);
        });
    }

    [Test]
    public async Task Release_WithTheWrongBookingId_DoesNotFreeAnOccupiedSpotEither()
    {
        var holder = Guid.NewGuid();
        await _service.ReserveAsync(_spot.SpotId, Actor, holder, null);
        await _service.OccupyAsync(_spot.SpotId, Actor, null, null);

        var result = await _service.ReleaseAsync(_spot.SpotId, Actor, Guid.NewGuid(), null);

        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(SpotReleaseOutcome.NotHeld));
            Assert.That(_spot.Status, Is.EqualTo(SpotStatus.Occupied));
        });
    }

    [Test]
    public async Task Release_WithTheRightBookingId_FreesTheSpot_ClearsTheFields_AndIncrementsTheLotOnce()
    {
        var booking = Guid.NewGuid();
        await _service.ReserveAsync(_spot.SpotId, Actor, booking, null);

        var result = await _service.ReleaseAsync(_spot.SpotId, Actor, booking, null);

        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(SpotReleaseOutcome.Released));
            Assert.That(_spot.Status, Is.EqualTo(SpotStatus.Available));
            Assert.That(_spot.ReservedByBookingId, Is.Null);
            Assert.That(_spot.ReservedAt, Is.Null);
            Assert.That(_lot.Increments, Is.EqualTo(1));
            Assert.That(_lot.Available, Is.EqualTo(TotalSpots));
        });
    }

    [Test]
    public async Task Release_Twice_IsASuccessfulNoOpTheSecondTime_AndTheLotCountsOnlyOnce()
    {
        var booking = Guid.NewGuid();
        await _service.ReserveAsync(_spot.SpotId, Actor, booking, null);
        await _service.ReleaseAsync(_spot.SpotId, Actor, booking, null);

        var second = await _service.ReleaseAsync(_spot.SpotId, Actor, booking, null);

        Assert.Multiple(() =>
        {
            Assert.That(second.Outcome, Is.EqualTo(SpotReleaseOutcome.AlreadyAvailable));
            Assert.That(_lot.Increments, Is.EqualTo(1));
            Assert.That(_lot.Available, Is.EqualTo(TotalSpots));
        });
    }

    [Test]
    public async Task Release_OnAnAvailableSpot_IsASuccessfulNoOp_WithNoLotChange()
    {
        var result = await _service.ReleaseAsync(_spot.SpotId, Actor, Guid.NewGuid(), null);

        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(SpotReleaseOutcome.AlreadyAvailable));
            Assert.That(_spot.Status, Is.EqualTo(SpotStatus.Available));
            Assert.That(_lot.Increments, Is.EqualTo(0));
            Assert.That(_events.Published, Is.Empty);
        });
    }

    [Test]
    public async Task Release_OfALegacyRow_WithNoHolder_IsAllowedForAnyBooking()
    {
        await _service.ReserveAsync(_spot.SpotId, Actor, null, null); // a row reserved before the holder column existed

        var result = await _service.ReleaseAsync(_spot.SpotId, Actor, Guid.NewGuid(), null);

        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(SpotReleaseOutcome.Released));
            Assert.That(_spot.Status, Is.EqualTo(SpotStatus.Available));
            Assert.That(_lot.Increments, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Release_WithNoBookingId_IsTheUnguardedAdminRepairRelease()
    {
        await _service.ReserveAsync(_spot.SpotId, Actor, Guid.NewGuid(), null);

        var result = await _service.ReleaseAsync(_spot.SpotId, Actor, null, null);

        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(SpotReleaseOutcome.Released));
            Assert.That(_spot.Status, Is.EqualTo(SpotStatus.Available));
            Assert.That(_spot.ReservedByBookingId, Is.Null);
            Assert.That(_lot.Increments, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Release_WithAnEmptyGuid_BehavesLikeNoBookingId()
    {
        // An unset proto3 string can arrive as Guid.Empty; it must not be mistaken for "a different booking".
        await _service.ReserveAsync(_spot.SpotId, Actor, Guid.NewGuid(), null);

        var result = await _service.ReleaseAsync(_spot.SpotId, Actor, Guid.Empty, null);

        Assert.That(result.Outcome, Is.EqualTo(SpotReleaseOutcome.Released));
    }

    // ── Work after the commit does not depend on the request token ───────────

    [Test]
    public async Task Reserve_WithAnAlreadyCancelledRequestToken_StillRunsAuditEventAndLotDecrement_WithLiveTokens()
    {
        var booking = Guid.NewGuid();

        await _service.ReserveAsync(_spot.SpotId, Actor, booking, null, CancelledToken());

        Assert.Multiple(() =>
        {
            Assert.That(_spot.Status, Is.EqualTo(SpotStatus.Reserved));
            Assert.That(_auditTokenCancelled, Is.EqualTo(new[] { false }), "audit row written with a live token");
            Assert.That(_events.Published, Is.EqualTo(new[] { (nameof(SpotReservedEvent), false) }));
            Assert.That(_lot.TokenCancelledAtCall, Is.EqualTo(new[] { false }));
            Assert.That(_lot.Available, Is.EqualTo(TotalSpots - 1), "the lot count was taken down");
        });
    }

    [Test]
    public async Task Release_WithAnAlreadyCancelledRequestToken_StillRunsAuditEventAndLotIncrement()
    {
        var booking = Guid.NewGuid();
        await _service.ReserveAsync(_spot.SpotId, Actor, booking, null);
        _auditTokenCancelled.Clear();
        _events.Published.Clear();

        await _service.ReleaseAsync(_spot.SpotId, Actor, booking, null, CancelledToken());

        Assert.Multiple(() =>
        {
            Assert.That(_auditTokenCancelled, Is.EqualTo(new[] { false }));
            Assert.That(_events.Published, Is.EqualTo(new[] { (nameof(SpotReleasedEvent), false) }));
            Assert.That(_lot.Available, Is.EqualTo(TotalSpots));
        });
    }

    [Test]
    public async Task Reserve_ALotUpdateFailure_StaysBestEffort_TheSpotIsStillReserved()
    {
        var failing = new Mock<ILotServiceClient>();
        failing.Setup(l => l.DecrementAvailableAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
               .ThrowsAsync(new InvalidOperationException("lot down"));
        var repo = new Mock<ISpotRepository>();
        repo.Setup(r => r.GetByIdAsync(_spot.SpotId, It.IsAny<CancellationToken>())).ReturnsAsync(_spot);
        var mapper = new MapperConfiguration(cfg => cfg.AddProfile<SpotProfile>(), NullLoggerFactory.Instance).CreateMapper();
        var service = new SpotService(repo.Object, _audit.Object, failing.Object, Mock.Of<IDistributedCache>(),
            _events, mapper, NullLogger<SpotService>.Instance);

        await service.ReserveAsync(_spot.SpotId, Actor, Guid.NewGuid(), null);

        Assert.That(_spot.Status, Is.EqualTo(SpotStatus.Reserved));
    }

    // ── Entity ───────────────────────────────────────────────────────────────

    [Test]
    public void Entity_NewSpot_HasNoHolder_AndReleaseClearsBothFields()
    {
        var spot = ParkingSpot.Create(LotId, Guid.NewGuid(), "B1", 1, SpotType.Standard,
            VehicleType.FourWheeler, false, false, 10m);
        Assert.Multiple(() =>
        {
            Assert.That(spot.ReservedByBookingId, Is.Null);
            Assert.That(spot.ReservedAt, Is.Null);
        });

        Assert.That(spot.Reserve(Guid.NewGuid()), Is.True);
        spot.Release();

        Assert.Multiple(() =>
        {
            Assert.That(spot.ReservedByBookingId, Is.Null);
            Assert.That(spot.ReservedAt, Is.Null);
        });
    }
}
