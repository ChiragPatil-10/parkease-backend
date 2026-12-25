using Microsoft.Extensions.Logging.Abstractions;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Services;
using ParkEase.Notification.Domain.Entities;
using ParkEase.Notification.Domain.Enums;
using ParkEase.Notification.Domain.Interfaces;

namespace ParkEase.Notification.Tests;

[TestFixture]
public class NotificationServiceTests
{
    private sealed class FakeAuth : IAuthServiceClient
    {
        public Exception? Throw;
        public UserContactInfo? Result = new(Guid.NewGuid(), "Driver@Example.test", "Test Driver");
        public Task<UserContactInfo?> GetUserContactAsync(Guid userId, CancellationToken ct = default)
            => Throw is not null ? throw Throw : Task.FromResult(Result);
    }

    private sealed class FakeTemplates : IEmailTemplateService
    {
        public Exception? Throw;
        public (string Subject, string HtmlBody) Render(string eventType, IReadOnlyDictionary<string, string> data)
            => Throw is not null ? throw Throw : ("Subject-" + eventType, "<p>body</p>");
    }

    private sealed class FakeSender : IEmailSender
    {
        public Exception? Throw;
        public int Sent;
        public Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default)
        {
            if (Throw is not null) throw Throw;
            Sent++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeRepo : INotificationRepository
    {
        public Exception? Throw;
        public List<NotificationLog> Rows { get; } = new();
        public Task AddAsync(NotificationLog log, CancellationToken ct = default)
        {
            if (Throw is not null) throw Throw;
            Rows.Add(log);
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<NotificationLog>> GetHistoryForRecipientAsync(
            string recipientEmail, int page, int pageSize, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<NotificationLog>>(Rows);
    }

    private FakeAuth _auth = null!;
    private FakeTemplates _templates = null!;
    private FakeSender _sender = null!;
    private FakeRepo _repo = null!;
    private NotificationService _sut = null!;

    private static readonly Guid BookingId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid PaymentId = Guid.Parse("99999999-8888-7777-6666-555555555555");

    [SetUp]
    public void SetUp()
    {
        _auth = new FakeAuth();
        _templates = new FakeTemplates();
        _sender = new FakeSender();
        _repo = new FakeRepo();
        _sut = new NotificationService(_auth, _templates, _sender, _repo, NullLogger<NotificationService>.Instance);
    }

    private static Dictionary<string, string> ConfirmedData() => new()
    {
        ["BookingId"] = BookingId.ToString(),
        ["LotName"] = "Whitefield Central Lot",
        ["SpotNumber"] = "A-02",
    };

    private static void AssertSafeText(NotificationLog row)
    {
        Assert.That(row.Title, Is.EqualTo("Booking confirmed"));
        Assert.That(row.Message, Is.EqualTo("Whitefield Central Lot, spot A-02."));
        Assert.That(row.BookingId, Is.EqualTo(BookingId));
    }

    [Test]
    public async Task Sent_StoresTitleMessageAndBookingId()
    {
        await _sut.SendByUserIdAsync(Guid.NewGuid(), "BookingConfirmed", BookingId, ConfirmedData());

        Assert.That(_repo.Rows, Has.Count.EqualTo(1));
        var row = _repo.Rows[0];
        Assert.That(row.Status, Is.EqualTo(NotificationStatus.Sent));
        Assert.That(row.Subject, Is.EqualTo("Subject-BookingConfirmed"), "email subject must not change");
        AssertSafeText(row);
    }

    [Test]
    public async Task SendDirect_StoresTitleMessageAndBookingId()
    {
        await _sut.SendDirectAsync("x@example.test", "BookingConfirmed", BookingId, ConfirmedData());

        Assert.That(_repo.Rows, Has.Count.EqualTo(1));
        AssertSafeText(_repo.Rows[0]);
    }

    [Test]
    public async Task Failed_SendFailure_StoresTitleMessageAndBookingId_AndKeepsRawErrorForOperators()
    {
        _sender.Throw = new InvalidOperationException("SMTP boom: 535 bad credentials");

        await _sut.SendByUserIdAsync(Guid.NewGuid(), "BookingConfirmed", BookingId, ConfirmedData());

        var row = _repo.Rows.Single();
        Assert.That(row.Status, Is.EqualTo(NotificationStatus.Failed));
        Assert.That(row.ErrorMessage, Does.Contain("SMTP boom"));
        AssertSafeText(row);
        Assert.That(row.Message, Does.Not.Contain("SMTP"));
    }

    private NotificationService WithAnotherDeliveryToCome() => new(
        _auth, _templates, _sender, _repo, NullLogger<NotificationService>.Instance,
        new DeliveryAttempt { CanBeRetried = true });

    [Test]
    public void ATemporaryFailure_GoesBackToTheQueue_WithoutAFailedRow()
    {
        _sender.Throw = new TimeoutException("mail server away");

        Assert.ThrowsAsync<TimeoutException>(() => WithAnotherDeliveryToCome()
            .SendByUserIdAsync(Guid.NewGuid(), "BookingConfirmed", BookingId, ConfirmedData()));
        Assert.That(_repo.Rows, Is.Empty);
    }

    [Test]
    public void AuthAway_GoesBackToTheQueue()
    {
        _auth.Throw = new HttpRequestException("auth down");

        Assert.ThrowsAsync<HttpRequestException>(() => WithAnotherDeliveryToCome()
            .SendByUserIdAsync(Guid.NewGuid(), "BookingConfirmed", BookingId, ConfirmedData()));
    }

    [Test]
    public async Task ARefusedEmail_IsStoredAsFailedAtOnce()
    {
        _sender.Throw = new EmailRejectedException("no such mailbox");

        await WithAnotherDeliveryToCome().SendByUserIdAsync(Guid.NewGuid(), "BookingConfirmed", BookingId, ConfirmedData());

        Assert.That(_repo.Rows.Single().Status, Is.EqualTo(NotificationStatus.Failed));
    }

    [Test]
    public void ASentEmail_IsNeverSentAgain_WhenOnlyTheLogRowFails()
    {
        _repo.Throw = new TimeoutException("database away");

        Assert.DoesNotThrowAsync(() => WithAnotherDeliveryToCome()
            .SendByUserIdAsync(Guid.NewGuid(), "BookingConfirmed", BookingId, ConfirmedData()));
        Assert.That(_sender.Sent, Is.EqualTo(1));
    }

    [Test]
    public async Task Failed_RenderFailure_StoresTitleMessageAndBookingId()
    {
        _templates.Throw = new KeyNotFoundException("no template");

        await _sut.SendByUserIdAsync(Guid.NewGuid(), "BookingConfirmed", BookingId, ConfirmedData());

        var row = _repo.Rows.Single();
        Assert.That(row.Status, Is.EqualTo(NotificationStatus.Failed));
        Assert.That(row.ErrorMessage, Does.Contain("Template render failed"));
        AssertSafeText(row);
    }

    [Test]
    public async Task Failed_AuthLookupFailure_StoresTitleMessageAndBookingId()
    {
        _auth.Throw = new HttpRequestException("auth down");

        await _sut.SendByUserIdAsync(Guid.NewGuid(), "BookingConfirmed", BookingId, ConfirmedData());

        var row = _repo.Rows.Single();
        Assert.That(row.Status, Is.EqualTo(NotificationStatus.Failed));
        Assert.That(row.RecipientEmail, Is.EqualTo("unknown"));
        Assert.That(row.ErrorMessage, Does.Contain("Auth lookup failed"));
        AssertSafeText(row);
        Assert.That(_sender.Sent, Is.EqualTo(0));
    }

    [Test]
    public async Task Failed_UserNotFound_StoresTitleMessageAndBookingId()
    {
        _auth.Result = null;

        await _sut.SendByUserIdAsync(Guid.NewGuid(), "BookingConfirmed", BookingId, ConfirmedData());

        var row = _repo.Rows.Single();
        Assert.That(row.Status, Is.EqualTo(NotificationStatus.Failed));
        AssertSafeText(row);
    }

    [Test]
    public async Task PaymentEvent_LinksToBooking_NotToPayment()
    {
        var data = new Dictionary<string, string>
        {
            ["BookingId"] = BookingId.ToString(),
            ["AmountPlain"] = "120.5",
            ["LotName"] = "Whitefield Central Lot",
        };

        await _sut.SendByUserIdAsync(Guid.NewGuid(), "PaymentCaptured", PaymentId, data);

        var row = _repo.Rows.Single();
        Assert.That(row.RelatedEntityId, Is.EqualTo(PaymentId));
        Assert.That(row.BookingId, Is.EqualTo(BookingId));
        Assert.That(row.Title, Is.EqualTo("Payment received"));
        Assert.That(row.Message, Is.EqualTo("₹120.50 paid for your booking at Whitefield Central Lot."));
    }

    [Test]
    public async Task CancelReasonText_IsNeverStored()
    {
        var data = ConfirmedData();
        data["CancelReason"] = "Razorpay error: BAD_REQUEST";

        await _sut.SendByUserIdAsync(Guid.NewGuid(), "BookingCancelled", BookingId, data);

        var row = _repo.Rows.Single();
        Assert.That(row.Message, Is.EqualTo("Whitefield Central Lot, spot A-02. The booking was cancelled."));
        Assert.That(row.Message, Does.Not.Contain("Razorpay"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("not-a-guid")]
    [TestCase("00000000-0000-0000-0000-000000000000")]
    public async Task MissingOrInvalidBookingId_GivesNullBookingId(string? value)
    {
        var data = new Dictionary<string, string>();
        if (value is not null) data["BookingId"] = value;

        await _sut.SendDirectAsync("x@example.test", "UserRegistered", Guid.NewGuid(), data);

        var row = _repo.Rows.Single();
        Assert.That(row.BookingId, Is.Null);
        Assert.That(row.Title, Is.EqualTo("Welcome to ParkEase"));
    }

    [Test]
    public void Sending_NeverThrows_EvenWhenEverythingFails()
    {
        _auth.Throw = new Exception("a");
        _repo.Throw = new Exception("db down");

        Assert.DoesNotThrowAsync(() =>
            _sut.SendByUserIdAsync(Guid.NewGuid(), "BookingConfirmed", BookingId, ConfirmedData()));

        _auth.Throw = null;
        _sender.Throw = new Exception("smtp");
        Assert.DoesNotThrowAsync(() =>
            _sut.SendByUserIdAsync(Guid.NewGuid(), "BookingConfirmed", BookingId, ConfirmedData()));
    }

    [Test]
    public void NullTemplateData_DoesNotThrow()
        => Assert.DoesNotThrowAsync(() =>
            _sut.SendDirectAsync("x@example.test", "BookingConfirmed", BookingId, null!));
}
