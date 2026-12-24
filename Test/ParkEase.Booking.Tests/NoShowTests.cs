using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Application.Validators;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Interfaces;
using ParkEase.Booking.Infrastructure.Background;
using ParkEase.Booking.Infrastructure.Data.Repositories;

namespace ParkEase.Booking.Tests;

/// <summary>A driver who never arrives keeps the spot for the paid hours, then the booking ends (PD-09, BE-029).</summary>
[TestFixture]
public class NoShowTests
{
    private static BookingEntity Confirmed(DateTime start, int? hours)
    {
        var b = BookingEntity.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            VehicleType.FourWheeler, start, 20m, Guid.NewGuid().ToString(), hours: hours);
        b.Confirm();
        return b;
    }

    [Test]
    public void PaidUntil_IsTheStartPlusTheHours_InUtc()
    {
        var utc = new DateTime(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc);

        Assert.Multiple(() =>
        {
            Assert.That(Confirmed(utc, 3).PaidUntil, Is.EqualTo(utc.AddHours(3)));
            Assert.That(Confirmed(utc.ToLocalTime(), 3).PaidUntil, Is.EqualTo(utc.AddHours(3)), "a start sent with an offset");
            Assert.That(Confirmed(utc, null).PaidUntil, Is.Null);
        });
    }

    [Test]
    public void CheckIn_WorksWhileTheTimeIsPaid_AndNotAfterwards()
    {
        var late  = Confirmed(DateTime.UtcNow.AddMinutes(-110), 2);
        var ended = Confirmed(DateTime.UtcNow.AddMinutes(-130), 2);

        Assert.DoesNotThrow(late.CheckIn);
        Assert.Throws<InvalidOperationException>(ended.CheckIn);
        Assert.That(ended.Status, Is.EqualTo(BookingStatus.Confirmed));
    }

    [Test]
    public async Task Sweep_SendsEveryMissedBookingToTheSaga_AndGivesOldBookingsTheLongestTime()
    {
        var now    = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
        var missed = Confirmed(now.AddHours(-3), 2);
        var repo   = new Mock<IBookingRepository>();
        var saga   = new Mock<ISagaTrigger>();
        repo.Setup(r => r.GetMissedAsync(now, now.AddHours(-4), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { missed });
        var scopes = new ServiceCollection().AddScoped(_ => repo.Object).AddScoped(_ => saga.Object).BuildServiceProvider();

        var count = await new NoShowSweeper(scopes.GetRequiredService<IServiceScopeFactory>(), new BookingRulesOptions(),
            new FixedClock(now), NullLogger<NoShowSweeper>.Instance).SweepOnceAsync();

        Assert.That(count, Is.EqualTo(1));
        saga.Verify(s => s.SendAsync(new MarkNoShowCommand(missed.BookingId), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public Task TheQuery_FindsOnlyConfirmedBookingsWhosePaidTimeIsOver() => TempPostgres.RunAsync(async cs =>
    {
        var now       = DateTime.UtcNow;
        var missed    = Confirmed(now.AddHours(-3), 2);
        var stillPaid = Confirmed(now.AddHours(-1), 2);
        var checkedIn = Confirmed(now.AddMinutes(-1), 1);
        checkedIn.CheckIn();
        typeof(BookingEntity).GetProperty(nameof(BookingEntity.PaidUntil))!.SetValue(checkedIn, now.AddHours(-1));
        var oldMissed = Confirmed(now.AddHours(-5), null);
        var oldRecent = Confirmed(now.AddHours(-3), null);

        await using (var ctx = TempPostgres.Context(cs))
        {
            ctx.Bookings.AddRange(missed, stillPaid, checkedIn, oldMissed, oldRecent);
            await ctx.SaveChangesAsync();
        }

        await using var read = TempPostgres.Context(cs);
        var found = await new BookingRepository(read).GetMissedAsync(now, now.AddHours(-4), 100);

        Assert.Multiple(() =>
        {
            Assert.That(found.Select(b => b.BookingId), Is.EqualTo(new[] { oldMissed.BookingId, missed.BookingId }));
            Assert.That(found[1].PaidTimeHasEnded(now), Is.True, "also after a round trip through the database");
        });
    });
}
