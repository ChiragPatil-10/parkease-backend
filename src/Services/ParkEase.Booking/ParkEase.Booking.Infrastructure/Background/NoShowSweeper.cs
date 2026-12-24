using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Application.Validators;
using ParkEase.Booking.Domain.Interfaces;

namespace ParkEase.Booking.Infrastructure.Background;

/// <summary>
/// Ends paid bookings whose driver never checked in, once the paid hours are over. The driver keeps the spot
/// for the whole time they paid for, so nobody who is merely late loses it; afterwards the spot is freed and
/// nothing is refunded. Works from the database like <see cref="PendingBookingSweeper"/>, and the saga does
/// the work, so a check-in that lands at the same moment wins.
/// </summary>
public sealed class NoShowSweeper : BackgroundService
{
    private const int BatchSize = 100;

    private readonly IServiceScopeFactory   _scopeFactory;
    private readonly BookingRulesOptions    _rules;
    private readonly TimeProvider           _clock;
    private readonly ILogger<NoShowSweeper> _logger;

    public NoShowSweeper(
        IServiceScopeFactory scopeFactory,
        BookingRulesOptions rules,
        TimeProvider clock,
        ILogger<NoShowSweeper> logger)
    {
        _scopeFactory = scopeFactory;
        _rules        = rules;
        _clock        = clock;
        _logger       = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_rules.NoShowSweepIntervalSeconds <= 0)
        {
            _logger.LogWarning("BookingRules:NoShowSweepIntervalSeconds is {Seconds}, so missed bookings will not be ended.",
                _rules.NoShowSweepIntervalSeconds);
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(5, _rules.NoShowSweepIntervalSeconds)));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await SweepOnceAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Never let one bad pass stop the sweeper.
                    _logger.LogError(ex, "No-show sweep failed; will retry on the next tick.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutting down
        }
    }

    /// <summary>One pass. Returns how many bookings were sent to be ended as a no-show.</summary>
    public async Task<int> SweepOnceAsync(CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;

        using var scope = _scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
        var saga = scope.ServiceProvider.GetRequiredService<ISagaTrigger>();

        // The paid hours of older bookings are unknown, so they get the longest bookable time.
        var missed = await repo.GetMissedAsync(now, now.AddHours(-_rules.MaxBookingHours), BatchSize, ct);

        foreach (var booking in missed)
        {
            _logger.LogInformation("Booking {BookingId} was never checked in and its paid time is over: no-show.",
                booking.BookingId);
            await saga.SendAsync(new MarkNoShowCommand(booking.BookingId), ct);
        }

        return missed.Count;
    }
}
