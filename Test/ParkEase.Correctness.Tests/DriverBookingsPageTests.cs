using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Application.Services;
using ParkEase.Booking.Application.Validators;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Infrastructure.Data;
using ParkEase.Booking.Infrastructure.Data.Repositories;

namespace ParkEase.Correctness.Tests;

/// <summary>GET /api/bookings/my in pages, newest first, optionally one status.</summary>
[TestFixture]
public class DriverBookingsPageTests
{
    private static readonly DateTime Now = new(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc);
    private readonly Guid _driver = Guid.NewGuid();
    private BookingDbContext _db = null!;
    private BookingService _service = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = new BookingDbContext(new DbContextOptionsBuilder<BookingDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        for (var i = 0; i < 60; i++)
        {
            var booking = Add(_driver);
            _db.Entry(booking).Property(b => b.CreatedAt).CurrentValue = Now.AddMinutes(i);
            if (i % 20 == 0) booking.Cancel("x", CancellationReason.Other);
        }
        Add(Guid.NewGuid());
        await _db.SaveChangesAsync();

        var mapper = new AutoMapper.MapperConfiguration(
            c => c.AddMaps(typeof(BookingService).Assembly), NullLoggerFactory.Instance).CreateMapper();
        _service = new BookingService(new BookingRepository(_db), Mock.Of<ISpotServiceClient>(), Mock.Of<IVehicleServiceClient>(),
            Mock.Of<ILotServiceClient>(), Mock.Of<ISagaTrigger>(), Mock.Of<IDistributedCache>(), mapper,
            NullLogger<BookingService>.Instance, new BookingCreationValidator(new BookingRulesOptions(), TimeProvider.System),
            new BookingRulesOptions());
    }

    [TearDown] public void TearDown() => _db.Dispose();

    private BookingEntity Add(Guid driver) => _db.Bookings.Add(BookingEntity.Create(driver, Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), VehicleType.FourWheeler, Now, 25m, Guid.NewGuid().ToString(), "Lot", "A-1", "Regular", "KA01AB1234")).Entity;

    [Test]
    public async Task Pages_FollowEachOther_NewestFirst_WithoutRepeats()
    {
        var pages = new[]
        {
            await _service.GetByDriverAsync(_driver, null, 1, 25), await _service.GetByDriverAsync(_driver, null, 2, 25),
            await _service.GetByDriverAsync(_driver, null, 3, 25), await _service.GetByDriverAsync(_driver, null, 4, 25)
        };

        Assert.That(pages.Select(p => p.Count), Is.EqualTo(new[] { 25, 25, 10, 0 }));
        var all = pages.SelectMany(p => p).ToList();
        Assert.That(all.Select(b => b.BookingId), Is.Unique);
        Assert.That(all.Select(b => b.CreatedAt), Is.Ordered.Descending);
        Assert.That(all.All(b => b.DriverId == _driver), Is.True);
    }

    [Test]
    public async Task Status_IsFiltered_AlsoPending()
    {
        Assert.That(await _service.GetByDriverAsync(_driver, "cancelled", 1, 20), Has.Count.EqualTo(3));
        Assert.That(await _service.GetByDriverAsync(_driver, "Pending", 3, 25), Has.Count.EqualTo(7));
    }

    [TestCase("Paid")]
    [TestCase("1")]
    public void AnUnknownStatus_IsRefused(string status)
        => Assert.ThrowsAsync<ArgumentException>(() => _service.GetByDriverAsync(_driver, status, 1, 20));

    [TestCase(0, 0, 1)]
    [TestCase(-5, 1000, 50)]
    [TestCase(int.MaxValue, int.MaxValue, 0)]
    public async Task OddPages_AreCorrected(int page, int size, int expected)
        => Assert.That(await _service.GetByDriverAsync(_driver, null, page, size), Has.Count.EqualTo(expected));
}
