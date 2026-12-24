using AutoMapper;
using Microsoft.Extensions.Logging.Abstractions;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Mappings;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;

namespace ParkEase.Booking.Tests;

[TestFixture]
public class BookingSnapshotAndCancelReasonTests
{
    private static readonly IMapper Mapper = new MapperConfiguration(
        cfg => cfg.AddProfile<BookingProfile>(), NullLoggerFactory.Instance).CreateMapper();

    private static BookingEntity New(string? lot = "Central Plaza", string? spot = "A2", string? type = "Standard", string? plate = "MH12AB1234") =>
        BookingEntity.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), VehicleType.FourWheeler,
            DateTime.UtcNow.AddMinutes(10), 20m, Guid.NewGuid().ToString(), lot, spot, type, plate);

    [Test]
    public void Response_MapsSnapshotFields()
    {
        var r = Mapper.Map<BookingResponse>(New());

        Assert.Multiple(() =>
        {
            Assert.That(r.LotName, Is.EqualTo("Central Plaza"));
            Assert.That(r.SpotNumber, Is.EqualTo("A2"));
            Assert.That(r.SpotType, Is.EqualTo("Standard"));
            Assert.That(r.PlateNumber, Is.EqualTo("MH12AB1234"));
            Assert.That(r.CancelReason, Is.Null);
        });
    }

    [Test]
    public void Create_WithoutSnapshot_LeavesFieldsNull()
    {
        var b = BookingEntity.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            VehicleType.FourWheeler, DateTime.UtcNow, 1m, "k");
        var r = Mapper.Map<BookingResponse>(b);

        Assert.That(new[] { r.LotName, r.SpotNumber, r.SpotType, r.PlateNumber, r.CancelReason }, Is.All.Null);
    }

    [TestCase(CancellationReason.DriverCancelled)]
    [TestCase(CancellationReason.PaymentTimeout)]
    [TestCase(CancellationReason.PaymentFailed)]
    [TestCase(CancellationReason.SpotUnavailable)]
    [TestCase(CancellationReason.Other)]
    public void Cancelled_ResponseCarriesTheEnumName_NotTheFreeText(CancellationReason code)
    {
        var b = New();
        b.Cancel("my secret free text", code);

        var r = Mapper.Map<BookingResponse>(b);

        Assert.Multiple(() =>
        {
            Assert.That(b.CancelReason, Is.EqualTo(code));
            Assert.That(r.CancelReason, Is.EqualTo(code.ToString()));
            Assert.That(r.CancelReason, Does.Not.Contain("secret"));
        });
    }

    [Test]
    public void Cancel_WithoutCode_StoresOther()
    {
        var b = New();
        b.Cancel("whatever");
        Assert.That(b.CancelReason, Is.EqualTo(CancellationReason.Other));
    }

    [Test]
    public void NonCancelledBooking_HasNullCancelReason()
    {
        var b = New();
        b.Confirm();
        Assert.That(Mapper.Map<BookingResponse>(b).CancelReason, Is.Null);
    }
}
