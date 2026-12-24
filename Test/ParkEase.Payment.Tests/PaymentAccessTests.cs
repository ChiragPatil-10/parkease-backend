using Microsoft.Extensions.Logging.Abstractions;
using ParkEase.Payment.Application.Exceptions;
using ParkEase.Payment.Application.Services;
using ParkEase.Payment.Domain.Entities;
using ParkEase.Payment.Infrastructure.Services;

namespace ParkEase.Payment.Tests;

/// <summary>Who may look at a payment (PD-07, BE-026).</summary>
[TestFixture]
public class PaymentAccessTests
{
    private readonly Guid _manager = Guid.NewGuid();
    private readonly PaymentEntity _payment = PaymentEntity.Create(Guid.NewGuid(), Guid.NewGuid(), 25m, "order_1");
    private FakeManagers _managers = null!;
    private PaymentService _service = null!;

    [SetUp]
    public void SetUp()
    {
        var repo = new FakePaymentRepository();
        repo.Seed(_payment);
        var gateway = new FakeGateway();
        _managers = new FakeManagers { ManagerId = _manager };
        _service  = new PaymentService(repo, gateway,
            new PaymentSettlementService(repo, gateway, new RecordingPublisher(), NullLogger<PaymentSettlementService>.Instance),
            Secrets.Options(), _managers);
    }

    [Test]
    public async Task TheManagerOfTheLot_SeesThePayment()
    {
        var byBooking = await _service.GetByBookingIdAsync(_payment.BookingId, _manager, PaymentViewer.Manager);
        var byId      = await _service.GetByIdAsync(_payment.PaymentId, _manager, PaymentViewer.Manager);

        Assert.That((byBooking.PaymentId, byId.PaymentId), Is.EqualTo((_payment.PaymentId, _payment.PaymentId)));
    }

    [Test]
    public void AnotherManager_IsToldItDoesNotExist()
    {
        AssertHidden(Guid.NewGuid());
    }

    [Test]
    public void WhenTheLotIsGone_NoManagerSeesIt()
    {
        _managers.ManagerId = null;
        AssertHidden(_manager);
    }

    private void AssertHidden(Guid requester)
    {
        Assert.ThrowsAsync<KeyNotFoundException>(
            () => _service.GetByBookingIdAsync(_payment.BookingId, requester, PaymentViewer.Manager));
        Assert.ThrowsAsync<KeyNotFoundException>(
            () => _service.GetByIdAsync(_payment.PaymentId, requester, PaymentViewer.Manager));
    }

    [Test]
    public async Task WhenBookingIsDown_AManagerSeesNothing_ButDriversAndAdminsAreNotAffected()
    {
        _managers.Failure = new TimeoutException();

        Assert.ThrowsAsync<ServiceUnavailableException>(
            () => _service.GetByIdAsync(_payment.PaymentId, _manager, PaymentViewer.Manager));
        Assert.That(await _service.GetByBookingIdAsync(_payment.BookingId, _payment.DriverId, PaymentViewer.Driver), Is.Not.Null);
        Assert.That(await _service.GetByIdAsync(_payment.PaymentId, Guid.NewGuid(), PaymentViewer.Admin), Is.Not.Null);
    }

    [Test]
    public void AnotherDriver_IsForbidden() =>
        Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => _service.GetByBookingIdAsync(_payment.BookingId, Guid.NewGuid(), PaymentViewer.Driver));
}
