using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ParkEase.Spot.Application.Interfaces;
using ParkEase.Spot.Domain.Interfaces;

namespace ParkEase.Spot.Infrastructure.Background;

/// <summary>
/// Sends the spot counts of every lot to ParkingLot at startup and then every ten minutes. This fills the
/// counts of lots that existed before they were counted, and repairs an update that was missed while
/// ParkingLot could not be reached. Sending unchanged counts has no effect there.
/// </summary>
public sealed class LotCountSync : BackgroundService
{
    private static readonly TimeSpan Interval      = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(15);

    private readonly IServiceScopeFactory  _scopeFactory;
    private readonly ILogger<LotCountSync> _logger;

    public LotCountSync(IServiceScopeFactory scopeFactory, ILogger<LotCountSync> logger)
    {
        _scopeFactory = scopeFactory;
        _logger       = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                var complete = await SyncAllAsync(stoppingToken);
                await Task.Delay(complete ? Interval : RetryInterval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutting down
        }
    }

    /// <summary>One pass over all lots. False when it could not be finished, for example because ParkingLot is down.</summary>
    public async Task<bool> SyncAllAsync(CancellationToken ct = default)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var repo  = scope.ServiceProvider.GetRequiredService<ISpotRepository>();
            var spots = scope.ServiceProvider.GetRequiredService<ISpotService>();

            foreach (var lotId in await repo.GetLotIdsAsync(ct))
                await spots.SyncLotCountsAsync(lotId, ct);

            return true;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("Lot spot counts could not be sent ({Error}); trying again shortly.", ex.Message);
            return false;
        }
    }
}
