using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Exceptions;
using ParkEase.Booking.Infrastructure.Data.Repositories;

namespace ParkEase.Booking.Tests;

/// <summary>One vehicle, one active booking, also when requests arrive together (PD-03). Runs on PostgreSQL.</summary>
[TestFixture]
public class OneActiveBookingPerVehicleTests
{
    private static BookingEntity Booking(Guid vehicleId, string? key = null) =>
        BookingEntity.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), vehicleId, VehicleType.FourWheeler,
            DateTime.UtcNow.AddMinutes(15), 20m, key ?? Guid.NewGuid().ToString());

    private static async Task<Exception?> TryAdd(string cs, BookingEntity booking)
    {
        await using var ctx = TempPostgres.Context(cs);
        try { await new BookingRepository(ctx).AddAsync(booking); return null; }
        catch (Exception ex) { return ex; }
    }

    [Test]
    public Task RequestsArrivingTogether_StoreExactlyOneBooking() => TempPostgres.RunAsync(async cs =>
    {
        var vehicle = Guid.NewGuid();

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => TryAdd(cs, Booking(vehicle))));

        Assert.Multiple(() =>
        {
            Assert.That(results.Count(r => r is null), Is.EqualTo(1));
            Assert.That(results.Where(r => r is not null), Is.All.TypeOf<VehicleAlreadyBookedException>());
        });
    });

    [Test]
    public Task AFinishedBooking_FreesTheVehicle_AndOtherVehiclesAreNotAffected() => TempPostgres.RunAsync(async cs =>
    {
        var vehicle = Guid.NewGuid();
        var first   = Booking(vehicle);

        Assert.That(await TryAdd(cs, first), Is.Null);
        Assert.That(await TryAdd(cs, Booking(Guid.NewGuid())), Is.Null, "another vehicle");

        await using (var ctx = TempPostgres.Context(cs))
        {
            var repo  = new BookingRepository(ctx);
            var saved = (await repo.GetByIdAsync(first.BookingId))!;
            saved.Cancel("test");
            await repo.UpdateAsync(saved);
        }

        Assert.That(await TryAdd(cs, Booking(vehicle)), Is.Null, "the cancelled booking no longer counts");
    });

    [Test]
    public Task ALot_CountsItsActiveBookingsOnly() => TempPostgres.RunAsync(async cs =>
    {
        var active   = Booking(Guid.NewGuid());
        var finished = Booking(Guid.NewGuid());
        typeof(BookingEntity).GetProperty(nameof(BookingEntity.LotId))!.SetValue(finished, active.LotId);
        finished.Cancel("test");
        await TryAdd(cs, active);
        await TryAdd(cs, finished);

        await using var ctx = TempPostgres.Context(cs);
        var repo = new BookingRepository(ctx);
        Assert.That(await repo.CountActiveByLotIdAsync(active.LotId), Is.EqualTo(1));
        Assert.That(await repo.CountActiveByLotIdAsync(Guid.NewGuid()), Is.Zero);
    });

    [Test]
    public Task AReusedKey_IsStillReportedAsADuplicateKey() => TempPostgres.RunAsync(async cs =>
    {
        Assert.That(await TryAdd(cs, Booking(Guid.NewGuid(), "same-key")), Is.Null);
        Assert.That(await TryAdd(cs, Booking(Guid.NewGuid(), "same-key")), Is.TypeOf<DuplicateIdempotencyKeyException>());
    });
}
