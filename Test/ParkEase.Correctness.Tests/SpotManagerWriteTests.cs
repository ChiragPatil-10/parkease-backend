using AutoMapper;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.Spot.Application.DTOs;
using ParkEase.Spot.Application.Exceptions;
using ParkEase.Spot.Application.Interfaces;
using ParkEase.Spot.Application.Mappings;
using ParkEase.Spot.Application.Services;
using ParkEase.Spot.Domain.Entities;
using ParkEase.Spot.Domain.Enums;
using ParkEase.Spot.Domain.Events;
using ParkEase.Spot.Domain.Interfaces;

namespace ParkEase.Correctness.Tests;

/// <summary>Managers may only add spots to their own lots (BE-003), and every edit is audited (BE-033).</summary>
[TestFixture]
public class SpotManagerWriteTests
{
    private static readonly Guid LotId = Guid.NewGuid();
    private static readonly Guid Owner = Guid.NewGuid();

    private Mock<ISpotRepository> _repo = null!;
    private List<SpotAuditLog> _audit = null!;
    private SpotService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _repo  = new Mock<ISpotRepository>();
        _audit = new List<SpotAuditLog>();

        var audit = new Mock<IAuditLogRepository>();
        audit.Setup(a => a.AddAsync(It.IsAny<SpotAuditLog>(), It.IsAny<CancellationToken>()))
             .Callback<SpotAuditLog, CancellationToken>((l, _) => _audit.Add(l)).Returns(Task.CompletedTask);

        var lots = new Mock<ILotServiceClient>();
        lots.Setup(l => l.GetLotAsync(LotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LotDto(LotId, Owner, true, true, 10, 10));

        var mapper = new MapperConfiguration(
            cfg => cfg.AddProfile<SpotProfile>(), NullLoggerFactory.Instance).CreateMapper();

        _service = new SpotService(_repo.Object, audit.Object, lots.Object, Mock.Of<IDistributedCache>(),
            Mock.Of<IEventPublisher>(), mapper, NullLogger<SpotService>.Instance);
    }

    private static CreateSpotRequest Single() =>
        new(LotId, "A1", 1, SpotType.Standard, VehicleType.FourWheeler, false, false, 20m);

    private static BulkCreateSpotRequest Bulk() =>
        new(LotId, [new CreateSpotItem("A1", 1, SpotType.Standard, VehicleType.FourWheeler, false, false, 20m)]);

    [Test]
    public void AnotherManager_CannotAddSpots_SingleOrBulk()
    {
        var other = Guid.NewGuid();

        Assert.ThrowsAsync<NotOwnerException>(() => _service.CreateAsync(other, Single(), null));
        Assert.ThrowsAsync<NotOwnerException>(() => _service.BulkCreateAsync(other, Bulk(), null));

        _repo.Verify(r => r.AddAsync(It.IsAny<ParkingSpot>(), It.IsAny<CancellationToken>()), Times.Never);
        _repo.Verify(r => r.AddRangeAsync(It.IsAny<IEnumerable<ParkingSpot>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task TheOwner_CanAddSpots_SingleAndBulk()
    {
        await _service.CreateAsync(Owner, Single(), null);
        await _service.BulkCreateAsync(Owner, Bulk(), null);

        _repo.Verify(r => r.AddAsync(It.Is<ParkingSpot>(s => s.ManagerId == Owner), It.IsAny<CancellationToken>()), Times.Once);
        _repo.Verify(r => r.AddRangeAsync(It.IsAny<IEnumerable<ParkingSpot>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task EditingASpot_WritesAnAuditRow_WithTheOldAndNewPrice()
    {
        var spot = ParkingSpot.Create(LotId, Owner, "A1", 1, SpotType.Standard, VehicleType.FourWheeler, false, false, 20m);
        _repo.Setup(r => r.GetByIdAsync(spot.SpotId, It.IsAny<CancellationToken>())).ReturnsAsync(spot);

        await _service.UpdateAsync(spot.SpotId, Owner, false,
            new UpdateSpotRequest(SpotType.Standard, VehicleType.FourWheeler, false, false, 35m, 1), "127.0.0.1");

        var row = _audit.Single();
        Assert.Multiple(() =>
        {
            Assert.That(row.Action, Is.EqualTo("UPDATE_SPOT"));
            Assert.That(row.BeforeStateJson, Does.Contain("20"));
            Assert.That(row.AfterStateJson, Does.Contain("35"));
        });
    }
}
