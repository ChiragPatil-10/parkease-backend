using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.ParkingLot.API.Controllers;
using ParkEase.ParkingLot.Application.DTOs;
using ParkEase.ParkingLot.Application.Exceptions;
using ParkEase.ParkingLot.Infrastructure.Geocoding;

namespace ParkEase.ParkingLot.Tests;

/// <summary>GET /lots/{id} is public, but a lot that is not approved is only for its manager and admins.</summary>
[TestFixture]
public class LotVisibilityTests
{
    private Harness _h = null!;

    [SetUp] public void SetUp() => _h = new Harness();
    [TearDown] public void TearDown() => _h.Dispose();

    private async Task<LotResponse> Get(Guid lotId, Guid? userId = null, string role = "Driver")
    {
        var identity = userId is { } id
            ? new ClaimsIdentity([new(ClaimTypes.NameIdentifier, id.ToString()), new(ClaimTypes.Role, role)], "test")
            : new ClaimsIdentity();
        var controller = new ParkingLotController(_h.Service, new ConfigurationBuilder().Build())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new(identity) } }
        };
        return ((ApiResponse<LotResponse>)((OkObjectResult)await controller.GetById(lotId, default)).Value!).Data!;
    }

    [Test]
    public async Task ARejectedLot_IsNotFound_ExceptForItsManagerAndAdmins()
    {
        var lot = await _h.SeedPendingAsync();
        Assert.ThrowsAsync<KeyNotFoundException>(() => Get(lot.LotId), "pending");
        await _h.Service.RejectAsync(lot.LotId, new RejectLotRequest("Wrong address"));

        Assert.ThrowsAsync<KeyNotFoundException>(() => Get(lot.LotId));
        Assert.ThrowsAsync<KeyNotFoundException>(() => Get(lot.LotId, Guid.NewGuid()));
        Assert.ThrowsAsync<KeyNotFoundException>(() => Get(lot.LotId, Guid.NewGuid(), "Manager"));

        Assert.That((await Get(lot.LotId, lot.ManagerId, "Manager")).ApprovalFeedback, Is.EqualTo("Wrong address"));
        Assert.That((await Get(lot.LotId, Guid.NewGuid(), "Admin")).ApprovalFeedback, Is.EqualTo("Wrong address"));
    }

    [Test]
    public async Task AnApprovedLot_IsPublic_WithoutTheAdminsNote()
    {
        var lot = await _h.Service.CreateAsync(Guid.NewGuid(), Harness.NewLotRequest());

        Assert.That((await Get(lot.LotId)).ApprovalFeedback, Is.Null);
        Assert.That((await Get(lot.LotId, lot.ManagerId, "Manager")).ApprovalFeedback, Is.Not.Null);

        var found = await _h.Service.SearchByCityAsync(new SearchLotsRequest(lot.City, null, null, 1, 10));
        Assert.That(found.Items.Single().ApprovalFeedback, Is.Null);
    }

    private sealed class Answers(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(status));
    }

    [Test]
    public void WhenNominatimIsDown_TheManagerIsAskedToTryAgain()
    {
        using var http = new HttpClient(new Answers(HttpStatusCode.ServiceUnavailable));
        var sut = new NominatimService(http, Mock.Of<IDistributedCache>(), NullLogger<NominatimService>.Instance);

        var ex = Assert.ThrowsAsync<ServiceUnavailableException>(() => sut.GeocodeAsync("Somewhere 1"))!;
        Assert.That(ex.Message, Is.EqualTo(NominatimService.UnavailableMessage));
    }
}
