using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Moq;
using ParkEase.Auth.API.Controllers;
using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Application.Services;
using ParkEase.Auth.Application.Validators;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;
using ParkEase.Auth.Domain.Events;
using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Tests.Unit;

[TestFixture]
public class RejectManagerFeedbackTests
{
    private sealed class RecordingEvents : IEventPublisher
    {
        public List<IDomainEvent> Published { get; } = new();
        public Task PublishAsync<T>(T domainEvent, CancellationToken ct = default) where T : IDomainEvent
        {
            Published.Add(domainEvent);
            return Task.CompletedTask;
        }
    }

    private Mock<IManagerApplicationRepository> _apps = null!;
    private RecordingEvents _events = null!;
    private List<AuditLog> _audit = null!;
    private AdminService _sut = null!;
    private ManagerApplication _app = null!;

    private static readonly Guid Actor = Guid.NewGuid();

    [SetUp]
    public void SetUp()
    {
        _apps   = new Mock<IManagerApplicationRepository>();
        _events = new RecordingEvents();
        _audit  = new List<AuditLog>();

        var auditRepo = new Mock<IAuditLogRepository>();
        auditRepo.Setup(a => a.AddAsync(It.IsAny<AuditLog>(), It.IsAny<CancellationToken>()))
                 .Callback((AuditLog l, CancellationToken _) => _audit.Add(l))
                 .Returns(Task.CompletedTask);

        _app = ManagerApplication.Create(Guid.NewGuid(), "Max Manager", "max@example.test", "9999999999", "Max Parking", "1 Main St");
        _apps.Setup(a => a.GetByIdAsync(_app.ApplicationId, It.IsAny<CancellationToken>())).ReturnsAsync(_app);

        _sut = new AdminService(Mock.Of<IUserRepository>(), auditRepo.Object, _apps.Object,
            Mock.Of<IRefreshTokenRepository>(), _events, new NoTransaction());
    }

    // ── service ──────────────────────────────────────────────────────────────

    [Test]
    public async Task Reject_WithFeedback_StoresPublishesAndAudits()
    {
        await _sut.RejectManagerAsync(Actor, _app.ApplicationId, "  Upload a valid licence.  ", "1.2.3.4");

        Assert.That(_app.Status, Is.EqualTo(ApplicationStatus.Rejected));
        Assert.That(_app.Feedback, Is.EqualTo("Upload a valid licence."));
        _apps.Verify(a => a.UpdateAsync(_app, It.IsAny<CancellationToken>()), Times.Once);

        var evt = _events.Published.OfType<ManagerApplicationRejectedEvent>().Single();
        Assert.That(evt.Feedback, Is.EqualTo("Upload a valid licence."));
        Assert.That(evt.BusinessName, Is.EqualTo("Max Parking"));

        var row = _audit.Single(a => a.Action == "REJECT_MANAGER");
        using var after = JsonDocument.Parse(row.AfterStateJson!);
        Assert.That(after.RootElement.GetProperty("Feedback").GetString(), Is.EqualTo("Upload a valid licence."));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task Reject_WithNoOrEmptyFeedback_StillWorks_AndStoresNull(string? feedback)
    {
        await _sut.RejectManagerAsync(Actor, _app.ApplicationId, feedback, null);

        Assert.That(_app.Status, Is.EqualTo(ApplicationStatus.Rejected));
        Assert.That(_app.Feedback, Is.Null);
        Assert.That(_events.Published.OfType<ManagerApplicationRejectedEvent>().Single().Feedback, Is.Null);
    }

    [Test]
    public void Reject_WithMoreThan500Characters_IsRefused_AndNothingChanges()
    {
        Assert.ThrowsAsync<ArgumentException>(
            async () => await _sut.RejectManagerAsync(Actor, _app.ApplicationId, new string('x', 501), null));

        Assert.That(_app.Status, Is.EqualTo(ApplicationStatus.Pending));
        Assert.That(_events.Published, Is.Empty);
        Assert.That(_audit, Is.Empty);
    }

    [Test]
    public async Task Reject_With500Characters_IsAccepted()
    {
        await _sut.RejectManagerAsync(Actor, _app.ApplicationId, new string('x', 500), null);
        Assert.That(_app.Feedback, Has.Length.EqualTo(500));
    }

    [Test]
    public void Reject_WithoutArgument_StillCompiles_ForOldCallers()
    {
        _app.Reject();
        Assert.That(_app.Feedback, Is.Null);
    }

    [Test]
    public async Task AdminList_ShowsFeedbackOfRejectedApplications()
    {
        _app.Reject("No licence");
        _apps.Setup(a => a.GetAllAsync(It.IsAny<ApplicationStatus?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync((new[] { _app }.AsEnumerable(), 1));

        var page = await _sut.GetManagerApplicationsAsync(ApplicationStatus.Rejected, 1, 10);

        Assert.That(page.Items.Single().Feedback, Is.EqualTo("No licence"));
    }

    // ── validator ────────────────────────────────────────────────────────────

    [Test]
    public void Validator_Allows500_Refuses501_AndAllowsNull()
    {
        var v = new RejectManagerRequestValidator();
        Assert.That(v.Validate(new RejectManagerRequest(new string('x', 500))).IsValid, Is.True);
        Assert.That(v.Validate(new RejectManagerRequest(new string('x', 501))).IsValid, Is.False);
        Assert.That(v.Validate(new RejectManagerRequest()).IsValid, Is.True);
    }

    // ── controller ───────────────────────────────────────────────────────────

    private static AdminController Controller(Mock<IAdminService> service)
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, Actor.ToString()) }, "test"))
        };
        return new AdminController(service.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
    }

    [Test]
    public async Task Controller_WithNoBody_Returns200_AndPassesNullFeedback()
    {
        var service = new Mock<IAdminService>();
        var id = Guid.NewGuid();

        var result = await Controller(service).RejectManager(id, null, default);

        Assert.That(result, Is.InstanceOf<OkObjectResult>());
        service.Verify(s => s.RejectManagerAsync(Actor, id, null, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Controller_WithBody_PassesTheFeedback()
    {
        var service = new Mock<IAdminService>();
        var id = Guid.NewGuid();

        var result = await Controller(service).RejectManager(id, new RejectManagerRequest("Not enough detail"), default);

        Assert.That(result, Is.InstanceOf<OkObjectResult>());
        service.Verify(s => s.RejectManagerAsync(Actor, id, "Not enough detail", It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void Controller_BodyIsOptional()
    {
        var parameter = typeof(AdminController).GetMethod(nameof(AdminController.RejectManager))!
            .GetParameters().Single(p => p.ParameterType == typeof(RejectManagerRequest));
        var fromBody = parameter.GetCustomAttribute<FromBodyAttribute>()!;

        Assert.That(fromBody.EmptyBodyBehavior, Is.EqualTo(EmptyBodyBehavior.Allow));
    }
}
