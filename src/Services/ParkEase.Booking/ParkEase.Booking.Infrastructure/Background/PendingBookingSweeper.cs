using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Application.Validators;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Interfaces;

namespace ParkEase.Booking.Infrastructure.Background;

/// <summary>
/// Cancels bookings that stayed Pending (unpaid) longer than BookingRules:PaymentTimeoutMinutes.
/// It works from the database, not from messages, so it also recovers a booking that is stuck
/// because the Payment service was down, or its queue did not exist, when the booking event
/// was published. Cancelling goes through the saga (CancelBookingCommand): the spot is released,
/// the booking cancelled and BookingCancelledEvent tells Payment to void the payment.
/// </summary>
public sealed class PendingBookingSweeper : BackgroundService
{
    private const int BatchSize = 100;
    internal const string CancelReason = "Payment was not received in time.";

    private readonly IServiceScopeFactory           _scopeFactory;
    private readonly BookingRulesOptions            _rules;
    private readonly TimeProvider                   _clock;
    private readonly ILogger<PendingBookingSweeper> _logger;

    public PendingBookingSweeper(
        IServiceScopeFactory scopeFactory,
        BookingRulesOptions rules,
        TimeProvider clock,
        ILogger<PendingBookingSweeper> logger)
    {
        _scopeFactory = scopeFactory;
        _rules        = rules;
        _clock        = clock;
        _logger       = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_rules.PaymentTimeoutMinutes <= 0)
        {
            _logger.LogWarning("BookingRules:PaymentTimeoutMinutes is {Minutes} — unpaid bookings will not be timed out.",
                _rules.PaymentTimeoutMinutes);
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Max(5, _rules.PaymentSweepIntervalSeconds));
        _logger.LogInformation(
            "Unpaid-booking sweeper started: timeout {Timeout} min, every {Interval} s.",
            _rules.PaymentTimeoutMinutes, interval.TotalSeconds);

        using var timer = new PeriodicTimer(interval);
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
                    _logger.LogError(ex, "Unpaid-booking sweep failed; will retry on the next tick.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutting down
        }
    }

    /// <summary>One pass: cancels every Pending booking older than the timeout. Returns how many were sent for cancellation.</summary>
    public async Task<int> SweepOnceAsync(CancellationToken ct = default)
    {
        var cutoff = _clock.GetUtcNow().UtcDateTime.AddMinutes(-_rules.PaymentTimeoutMinutes);

        using var scope = _scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
        var saga = scope.ServiceProvider.GetRequiredService<ISagaTrigger>();

        var stale = await repo.GetPendingCreatedBeforeAsync(cutoff, BatchSize, ct);

        foreach (var booking in stale)
        {
            _logger.LogWarning(
                "Booking {BookingId} was created {CreatedAt:o} and is still unpaid — cancelling.",
                booking.BookingId, booking.CreatedAt);

            await saga.SendAsync(new CancelBookingCommand(booking.BookingId, CancelReason, CancellationReason.PaymentTimeout), ct);
        }

        return stale.Count;
    }
}
