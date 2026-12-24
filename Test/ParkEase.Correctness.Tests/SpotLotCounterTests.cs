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
/// The lot's AvailableSpots counts spots in the Available state, so exactly:
///   Available -> Reserved  : -1
///   Reserved  -> Occupied  :  0   (still not available)
///   Reserved/Occupied -> Available : +1
/// </summary>
[TestFixture]
public class SpotLotCounterTests
{
    private static readonly Guid LotId = Guid.NewGuid();
    private const int TotalSpots = 5;

    private sealed class FakeLotClient : ILotServiceClient
    {
        public int Available { get; private set; } = TotalSpots;
        public int Decrements { get; private set; }
        public int Increments { get; private set; }

        public Task<LotDto?> GetLotAsync(Guid lotId, CancellationToken ct = default) =>
            Task.FromResult<LotDto?>(null);

        public Task DecrementAvailableAsync(Guid lotId, CancellationToken ct = default)
        {
            Decrements++;
            if (Available <= 0) throw new InvalidOperationException("No available spots.");
            Available--;
            return Task.CompletedTask;
        }

        public Task IncrementAvailableAsync(Guid lotId, CancellationToken ct = default)
        {
            Increments++;
            if (Available >= TotalSpots) throw new InvalidOperationException("Available spots already at maximum.");
            Available++;
            return Task.CompletedTask;
        }
    }

    private FakeLotClient _lot     = null!;
    private ParkingSpot   _spot    = null!;
    private SpotService   _service = null!;

    [SetUp]
    public void SetUp()
    {
        _lot  = new FakeLotClient();
        _spot = ParkingSpot.Create(LotId, Guid.NewGuid(), "A1", 1, SpotType.Standard,
            VehicleType.FourWheeler, false, false, 20m);

        var repo = new Mock<ISpotRepository>();
        repo.Setup(r => r.GetByIdAsync(_spot.SpotId, It.IsAny<CancellationToken>())).ReturnsAsync(_spot);

        var mapper = new MapperConfiguration(
            cfg => cfg.AddProfile<SpotProfile>(), NullLoggerFactory.Instance).CreateMapper();

        _service = new SpotService(
            repo.Object, Mock.Of<IAuditLogRepository>(), _lot, Mock.Of<IDistributedCache>(),
            Mock.Of<IEventPublisher>(), mapper, NullLogger<SpotService>.Instance);
    }

    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid BookingId = Guid.NewGuid();

    [Test]
    public async Task Reserve_DecrementsOnce()
    {
        await _service.ReserveAsync(_spot.SpotId, Actor, BookingId, null);

        Assert.That(_lot.Available, Is.EqualTo(TotalSpots - 1));
    }

    [Test]
    public async Task Occupy_DoesNotChangeTheCounter()
    {
        await _service.ReserveAsync(_spot.SpotId, Actor, BookingId, null);

        await _service.OccupyAsync(_spot.SpotId, Actor, null, null);

        Assert.That(_lot.Available, Is.EqualTo(TotalSpots - 1),
            "Reserved -> Occupied must not take a second spot out of the lot's count");
    }

    [Test]
    public async Task Release_IncrementsOnce_FromReserved()
    {
        await _service.ReserveAsync(_spot.SpotId, Actor, BookingId, null);

        await _service.ReleaseAsync(_spot.SpotId, Actor, BookingId, null);

        Assert.Multiple(() =>
        {
            Assert.That(_lot.Available, Is.EqualTo(TotalSpots));
            Assert.That(_lot.Increments, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task FullLifecycle_ReserveOccupyRelease_ReturnsTheCounterToItsStart()
    {
        await _service.ReserveAsync(_spot.SpotId, Actor, BookingId, null);
        await _service.OccupyAsync(_spot.SpotId, Actor, null, null);
        await _service.ReleaseAsync(_spot.SpotId, Actor, BookingId, null);

        Assert.Multiple(() =>
        {
            Assert.That(_lot.Available, Is.EqualTo(TotalSpots));
            Assert.That(_lot.Decrements, Is.EqualTo(1));
            Assert.That(_lot.Increments, Is.EqualTo(1));
        });
    }
}
