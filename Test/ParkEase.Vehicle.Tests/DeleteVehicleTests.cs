using AutoMapper;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.Vehicle.Application.DTOs;
using ParkEase.Vehicle.Application.Exceptions;
using ParkEase.Vehicle.Application.Interfaces;
using ParkEase.Vehicle.Application.Services;
using ParkEase.Vehicle.Domain.Entities;
using ParkEase.Vehicle.Domain.Enums;
using ParkEase.Vehicle.Domain.Interfaces;

namespace ParkEase.Vehicle.Tests;

/// <summary>A vehicle with an active booking cannot be deleted (PD-02, BE-014).</summary>
[TestFixture]
public class DeleteVehicleTests
{
    private readonly VehicleEntity _vehicle =
        VehicleEntity.Create(Guid.NewGuid(), "KA05AB1234", VehicleType.FourWheeler, "Hyundai", "Creta");

    private Mock<IVehicleRepository> _repo = null!;
    private Mock<IBookingServiceClient> _bookings = null!;
    private VehicleService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _repo = new Mock<IVehicleRepository>();
        _repo.Setup(r => r.GetByIdAsync(_vehicle.VehicleId, It.IsAny<CancellationToken>())).ReturnsAsync(_vehicle);
        _bookings = new Mock<IBookingServiceClient>();
        _service = new VehicleService(_repo.Object, _bookings.Object, Mock.Of<IEventPublisher>(), Mock.Of<IMapper>(),
            NullLogger<VehicleService>.Instance);
    }

    private void ActiveBookings(int count) =>
        _bookings.Setup(b => b.CheckActiveBookingsAsync(_vehicle.VehicleId, It.IsAny<CancellationToken>()))
                 .ReturnsAsync(new ActiveBookingsCheck(count > 0, count));

    private void AssertDeleted(Times times) =>
        _repo.Verify(r => r.DeleteAsync(It.IsAny<VehicleEntity>(), It.IsAny<CancellationToken>()), times);

    [Test]
    public void WithAnActiveBooking_IsRefused()
    {
        ActiveBookings(1);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.DeleteAsync(_vehicle.VehicleId, _vehicle.DriverId))!;

        Assert.That(ex.Message, Is.EqualTo(VehicleService.HasActiveBookingMessage));
        AssertDeleted(Times.Never());
    }

    [Test]
    public async Task WithoutBookings_IsDeleted()
    {
        ActiveBookings(0);

        await _service.DeleteAsync(_vehicle.VehicleId, _vehicle.DriverId);

        AssertDeleted(Times.Once());
    }

    [Test]
    public void WhenTheBookingsCannotBeChecked_NothingIsDeleted()
    {
        _bookings.Setup(b => b.CheckActiveBookingsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                 .ThrowsAsync(new TimeoutException());

        Assert.ThrowsAsync<ServiceUnavailableException>(
            () => _service.DeleteAsync(_vehicle.VehicleId, _vehicle.DriverId));
        AssertDeleted(Times.Never());
    }

    [Test]
    public void SomeoneElsesVehicle_IsForbidden_WithoutLookingAtItsBookings()
    {
        Assert.ThrowsAsync<NotOwnerException>(() => _service.DeleteAsync(_vehicle.VehicleId, Guid.NewGuid()));
        _bookings.VerifyNoOtherCalls();
        AssertDeleted(Times.Never());
    }
}
