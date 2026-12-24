extern alias SpotInfra;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.Spot.Application.Interfaces;
using ParkEase.Spot.Domain.Interfaces;
using SpotInfra::ParkEase.Spot.Infrastructure.Background;

namespace ParkEase.Correctness.Tests;

/// <summary>The background repair of the lot counts (PD-06).</summary>
[TestFixture]
public class LotCountSyncTests
{
    private readonly Guid[] _lots = { Guid.NewGuid(), Guid.NewGuid() };
    private Mock<ISpotService> _spots = null!;
    private LotCountSync _sync = null!;

    [SetUp]
    public void SetUp()
    {
        _spots = new Mock<ISpotService>();
        var repo = new Mock<ISpotRepository>();
        repo.Setup(r => r.GetLotIdsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_lots);
        var scopes = new ServiceCollection().AddScoped(_ => repo.Object).AddScoped(_ => _spots.Object).BuildServiceProvider();
        _sync = new LotCountSync(scopes.GetRequiredService<IServiceScopeFactory>(), NullLogger<LotCountSync>.Instance);
    }

    [TearDown] public void TearDown() => _sync.Dispose();

    [Test]
    public async Task EveryLotWithSpots_IsSent()
    {
        Assert.That(await _sync.SyncAllAsync(), Is.True);
        foreach (var lot in _lots)
            _spots.Verify(s => s.SyncLotCountsAsync(lot, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task WhenParkingLotIsDown_ThePassIsReportedAsUnfinished_SoItIsRetriedSoon()
    {
        _spots.Setup(s => s.SyncLotCountsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
              .ThrowsAsync(new InvalidOperationException("down"));
        Assert.That(await _sync.SyncAllAsync(), Is.False);
    }
}
