using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ParkEase.Notification.API.Controllers;
using ParkEase.Notification.Application.DTOs;
using ParkEase.Notification.Application.Mapping;
using ParkEase.Notification.Domain.Entities;
using ParkEase.Notification.Domain.Interfaces;

namespace ParkEase.Notification.Tests;

[TestFixture]
public class HistoryApiTests
{
    private static readonly Guid BookingId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid PaymentId = Guid.Parse("99999999-8888-7777-6666-555555555555");

    // ── mapper ───────────────────────────────────────────────────────────────

    [Test]
    public void NewRow_UsesStoredTitleMessageAndBookingId()
    {
        var log = NotificationLog.CreateSent(
            "Driver@Example.test", "PaymentCaptured", "Payment Receipt — ParkEase", PaymentId,
            "Payment received", "₹120 paid for your booking.", BookingId);

        var r = NotificationHistoryMapper.ToResponse(log);

        Assert.That(r.Title, Is.EqualTo("Payment received"));
        Assert.That(r.Message, Is.EqualTo("₹120 paid for your booking."));
        Assert.That(r.BookingId, Is.EqualTo(BookingId));
        Assert.That(r.RelatedEntityId, Is.EqualTo(PaymentId));
        Assert.That(r.Status, Is.EqualTo("Sent"));
        Assert.That(r.RecipientEmail, Is.EqualTo("driver@example.test"));
    }

    [Test]
    public void OldRow_NullTitle_UsesFallbackTitle_AndNullMessage()
    {
        var log = NotificationLog.CreateSent("a@example.test", "BookingConfirmed", "Booking Confirmed 🎉", BookingId);

        var r = NotificationHistoryMapper.ToResponse(log);

        Assert.That(r.Title, Is.EqualTo("Booking confirmed"));
        Assert.That(r.Message, Is.Null);
        Assert.That(r.Subject, Is.EqualTo("Booking Confirmed 🎉"));
    }

    [TestCase("BookingCreated")]
    [TestCase("BookingConfirmed")]
    [TestCase("BookingCancelled")]
    [TestCase("BookingCompleted")]
    [TestCase("BookingNoShow")]
    public void OldBookingRow_BookingIdComesFromRelatedEntityId(string eventType)
    {
        var log = NotificationLog.CreateSent("a@example.test", eventType, "s", BookingId);

        Assert.That(NotificationHistoryMapper.ToResponse(log).BookingId, Is.EqualTo(BookingId));
    }

    [TestCase("PaymentCaptured")]
    [TestCase("PaymentRefunded")]
    [TestCase("UserRegistered")]
    [TestCase("LotApproved")]
    public void OldPaymentOrOtherRow_HasNoBookingId(string eventType)
    {
        var log = NotificationLog.CreateSent("a@example.test", eventType, "s", PaymentId);

        Assert.That(NotificationHistoryMapper.ToResponse(log).BookingId, Is.Null);
    }

    [Test]
    public void StoredBookingId_WinsOverRelatedEntityId()
    {
        var other = Guid.NewGuid();
        var log = NotificationLog.CreateSent("a@example.test", "BookingConfirmed", "s", other, "T", "M", BookingId);

        Assert.That(NotificationHistoryMapper.ToResponse(log).BookingId, Is.EqualTo(BookingId));
    }

    [Test]
    public void FailedRow_NeverExposesErrorText_AndStatusIsFailed()
    {
        const string secret = "Brevo 401: api-key xkeysib-SECRET rejected";
        var log = NotificationLog.CreateFailed(
            "a@example.test", "BookingConfirmed", "BookingConfirmed", BookingId, secret,
            "Booking confirmed", "Your parking spot is reserved.", BookingId);

        var r = NotificationHistoryMapper.ToResponse(log);
        var json = JsonSerializer.Serialize(r, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.That(r.Status, Is.EqualTo("Failed"));
        Assert.That(json, Does.Not.Contain("SECRET"));
        Assert.That(json, Does.Not.Contain("rejected"));
    }

    [Test]
    public void ResponseJson_HasNoErrorMessageProperty_AndExpectedShape()
    {
        var log = NotificationLog.CreateFailed("a@example.test", "BookingConfirmed", "BookingConfirmed", BookingId, "boom");

        var json = JsonSerializer.Serialize(
            NotificationHistoryMapper.ToResponse(log), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var doc = JsonDocument.Parse(json);
        var names = doc.RootElement.EnumerateObject().Select(p => p.Name).ToArray();

        Assert.That(names, Is.EqualTo(new[]
        {
            "id", "recipientEmail", "eventType", "title", "message", "subject",
            "status", "sentAt", "bookingId", "relatedEntityId",
        }));
        Assert.That(names, Does.Not.Contain("errorMessage").IgnoreCase);
        Assert.That(typeof(NotificationHistoryResponse).GetProperty("ErrorMessage"), Is.Null);
    }

    // ── paging ───────────────────────────────────────────────────────────────

    [TestCase(1, 20, 1, 20)]
    [TestCase(0, 0, 1, 1)]
    [TestCase(-5, -1, 1, 1)]
    [TestCase(3, 500, 3, 50)]
    [TestCase(2, 50, 2, 50)]
    [TestCase(2, 51, 2, 50)]
    public void HistoryPaging_Clamps(int page, int size, int expectedPage, int expectedSize)
        => Assert.That(HistoryPaging.Clamp(page, size), Is.EqualTo((expectedPage, expectedSize)));

    private sealed class CapturingRepo : INotificationRepository
    {
        public (int Page, int PageSize)? Captured;
        public List<NotificationLog> Rows { get; } = new();
        public Task AddAsync(NotificationLog log, CancellationToken ct = default) => Task.CompletedTask;
        public Task<IReadOnlyList<NotificationLog>> GetHistoryForRecipientAsync(
            string recipientEmail, int page, int pageSize, CancellationToken ct = default)
        {
            Captured = (page, pageSize);
            return Task.FromResult<IReadOnlyList<NotificationLog>>(Rows);
        }
    }

    private static NotificationController CreateController(CapturingRepo repo)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.Email, "driver@example.test") }, "test"));
        return new NotificationController(repo)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } }
        };
    }

    [TestCase(0, 0, 1, 1)]
    [TestCase(-3, 500, 1, 50)]
    [TestCase(2, 20, 2, 20)]
    public async Task Controller_ClampsPagingBeforeQuerying(int page, int size, int expectedPage, int expectedSize)
    {
        var repo = new CapturingRepo();

        await CreateController(repo).GetMyHistory(page, size);

        Assert.That(repo.Captured, Is.EqualTo((expectedPage, expectedSize)));
    }

    [Test]
    public async Task Controller_ReturnsMappedFlatArray()
    {
        var repo = new CapturingRepo();
        repo.Rows.Add(NotificationLog.CreateSent("driver@example.test", "PaymentCaptured", "s", PaymentId,
            "Payment received", "₹120 paid for your booking.", BookingId));
        repo.Rows.Add(NotificationLog.CreateSent("driver@example.test", "BookingConfirmed", "s", BookingId));

        var result = await CreateController(repo).GetMyHistory();

        var body = (ApiResponse<IEnumerable<NotificationHistoryResponse>>)((OkObjectResult)result).Value!;
        var rows = body.Data!.ToList();
        Assert.That(rows, Has.Count.EqualTo(2));
        Assert.That(rows[0].BookingId, Is.EqualTo(BookingId));
        Assert.That(rows[1].Title, Is.EqualTo("Booking confirmed"));
        Assert.That(rows[1].BookingId, Is.EqualTo(BookingId));
    }
}
