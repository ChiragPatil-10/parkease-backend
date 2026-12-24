using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.ParkingLot.API.Controllers;
using ParkEase.ParkingLot.API.Middleware;
using ParkEase.ParkingLot.Application.DTOs;

namespace ParkEase.ParkingLot.Tests;

/// <summary>The reject endpoint as a client sees it: routing, roles, and the status/body mapping.</summary>
[TestFixture]
public class RejectEndpointTests
{
    private Harness _h = null!;
    private ParkingLotController _controller = null!;

    [SetUp]
    public void SetUp()
    {
        _h = new Harness();
        _controller = new ParkingLotController(_h.Service, new ConfigurationBuilder().Build());
    }

    [TearDown] public void TearDown() => _h.Dispose();

    // ── route + role ─────────────────────────────────────────────────────────

    [Test]
    public void Reject_IsAdminOnly_PutOnIdSlashReject()
    {
        var method = typeof(ParkingLotController).GetMethod(nameof(ParkingLotController.Reject))!;

        var put = method.GetCustomAttribute<HttpPutAttribute>()!;
        var auth = method.GetCustomAttribute<AuthorizeAttribute>()!;

        Assert.That(put.Template, Is.EqualTo("{id:guid}/reject"));
        Assert.That(auth.Roles, Is.EqualTo("Admin"));
        Assert.That(typeof(ParkingLotController).GetCustomAttribute<RouteAttribute>()!.Template,
            Is.EqualTo("api/v1/lots"));
    }

    [Test]
    public void Approve_IsStillAdminOnly()
    {
        var method = typeof(ParkingLotController).GetMethod(nameof(ParkingLotController.Approve))!;

        Assert.That(method.GetCustomAttribute<AuthorizeAttribute>()!.Roles, Is.EqualTo("Admin"));
        Assert.That(method.GetCustomAttribute<HttpPutAttribute>()!.Template, Is.EqualTo("{id:guid}/approve"));
    }

    [Test]
    public void AdminListEndpoints_AreAdminOnly()
    {
        foreach (var name in new[] { nameof(ParkingLotController.GetPending), nameof(ParkingLotController.GetAll) })
            Assert.That(typeof(ParkingLotController).GetMethod(name)!.GetCustomAttribute<AuthorizeAttribute>()!.Roles,
                Is.EqualTo("Admin"), name);
    }

    // ── success ──────────────────────────────────────────────────────────────

    [Test]
    public async Task Reject_Success_Is200_WithTheRejectedLot()
    {
        var lot = await _h.SeedPendingAsync();

        var (status, body) = await Invoke(() => _controller.Reject(lot.LotId, new RejectLotRequest("  Add photos  "), default));

        Assert.That(status, Is.EqualTo(200));
        Assert.That(body.GetProperty("success").GetBoolean(), Is.True);
        Assert.That(body.GetProperty("message").GetString(), Is.EqualTo("Lot rejected."));
        var data = body.GetProperty("data");
        Assert.That(data.GetProperty("approvalStatus").GetString(), Is.EqualTo("Rejected"));
        Assert.That(data.GetProperty("isApproved").GetBoolean(), Is.False);
        Assert.That(data.GetProperty("isOpen").GetBoolean(), Is.False);
        Assert.That(data.GetProperty("approvalFeedback").GetString(), Is.EqualTo("Add photos"));
    }

    [Test]
    public async Task Reject_WithNoBody_IsAllowed()
    {
        var lot = await _h.SeedPendingAsync();

        var (status, body) = await Invoke(() => _controller.Reject(lot.LotId, null, default));

        Assert.That(status, Is.EqualTo(200));
        Assert.That(body.GetProperty("data").GetProperty("approvalFeedback").ValueKind, Is.EqualTo(JsonValueKind.Null));
    }

    // ── errors ───────────────────────────────────────────────────────────────

    [Test]
    public async Task Reject_NotPending_Is409_WithTheMessage()
    {
        var lot = await _h.SeedPendingAsync();
        await _h.Service.RejectAsync(lot.LotId, new RejectLotRequest());

        var (status, body) = await Invoke(() => _controller.Reject(lot.LotId, new RejectLotRequest("again"), default));

        Assert.That(status, Is.EqualTo(409));
        Assert.That(body.GetProperty("success").GetBoolean(), Is.False);
        Assert.That(body.GetProperty("message").GetString(), Is.EqualTo("Lot is not pending approval."));
    }

    [Test]
    public async Task Approve_NotPending_Is409_WithTheMessage()
    {
        var created = await _h.Service.CreateAsync(Guid.NewGuid(), Harness.NewLotRequest());

        var (status, body) = await Invoke(() => _controller.Approve(created.LotId, new ApproveLotRequest(), default));

        Assert.That(status, Is.EqualTo(409));
        Assert.That(body.GetProperty("message").GetString(), Is.EqualTo("Lot is not pending approval."));
    }

    [Test]
    public async Task Reject_FeedbackOver500_Is400()
    {
        var lot = await _h.SeedPendingAsync();

        var (status, body) = await Invoke(() => _controller.Reject(lot.LotId, new RejectLotRequest(new string('x', 501)), default));

        Assert.That(status, Is.EqualTo(400));
        Assert.That(body.GetProperty("success").GetBoolean(), Is.False);
        Assert.That(body.GetProperty("message").GetString(), Does.Contain("500"));
    }

    [Test]
    public async Task Reject_UnknownLot_Is404()
    {
        var (status, _) = await Invoke(() => _controller.Reject(Guid.NewGuid(), new RejectLotRequest(), default));

        Assert.That(status, Is.EqualTo(404));
    }

    // ── runs the controller action behind the real exception middleware ───────

    private static async Task<(int Status, JsonElement Body)> Invoke(Func<Task<IActionResult>> action)
    {
        var env = new Mock<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>();
        env.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);

        IActionResult? result = null;
        var middleware = new ExceptionHandlingMiddleware(
            async _ => result = await action(), NullLogger<ExceptionHandlingMiddleware>.Instance, env.Object);

        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        await middleware.InvokeAsync(ctx);

        if (result is ObjectResult ok)
        {
            var json = JsonSerializer.Serialize(ok.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return (ok.StatusCode ?? 200, JsonDocument.Parse(json).RootElement.Clone());
        }

        ctx.Response.Body.Position = 0;
        var text = await new StreamReader(ctx.Response.Body).ReadToEndAsync();
        return (ctx.Response.StatusCode, JsonDocument.Parse(text).RootElement.Clone());
    }
}
