using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Configuration;
using Moq;
using ParkEase.ParkingLot.API.Controllers;
using ParkEase.ParkingLot.Application.DTOs;
using ParkEase.ParkingLot.Application.Interfaces;
using ParkEase.ParkingLot.Application.Validators;

namespace ParkEase.ParkingLot.Tests;

/// <summary>The two public searches refuse impossible values instead of running them (BE-023).</summary>
[TestFixture]
public class PublicSearchValidationTests
{
    private Mock<IParkingLotService> _service = null!;
    private ParkingLotController _controller = null!;

    [SetUp]
    public void SetUp()
    {
        _service    = new Mock<IParkingLotService>();
        _controller = new ParkingLotController(_service.Object, new ConfigurationBuilder().Build());
    }

    private Task<IActionResult> Nearby(double lat, double lng, double radius) =>
        _controller.Nearby(new NearbyLotsRequestValidator(), lat, lng, radius);

    private Task<IActionResult> Search(string city, int page, int pageSize) =>
        _controller.Search(new SearchLotsRequestValidator(), city, page: page, pageSize: pageSize);

    [TestCase(91, 77, 2)]
    [TestCase(12, 181, 2)]
    [TestCase(double.NaN, 77, 2)]
    [TestCase(12, 77, 0)]
    [TestCase(12, 77, 20000)]
    public async Task Nearby_OutOfRange_Is422_AndIsNotRun(double lat, double lng, double radius)
    {
        var result = await Nearby(lat, lng, radius);

        var body = (ApiResponse<object>)((UnprocessableEntityObjectResult)result).Value!;
        Assert.That(body.Errors, Is.Not.Empty);
        _service.VerifyNoOtherCalls();
    }

    [TestCase("", 1, 10)]
    [TestCase("Pune", 0, 10)]
    [TestCase("Pune", 1, 0)]
    [TestCase("Pune", 1, 51)]
    public async Task Search_OutOfRange_Is422_AndIsNotRun(string city, int page, int pageSize)
    {
        Assert.That(await Search(city, page, pageSize), Is.TypeOf<UnprocessableEntityObjectResult>());
        _service.VerifyNoOtherCalls();
    }

    [Test]
    public async Task ValidRequests_AreRun()
    {
        Assert.That(await Nearby(12.97, 77.59, 5), Is.TypeOf<OkObjectResult>());
        Assert.That(await Search("Pune", 1, 50), Is.TypeOf<OkObjectResult>());
    }

    [TestCase("latitude")]
    [TestCase("longitude")]
    public void Nearby_CoordinatesMustBeSent_SoAMissingOneIsNotReadAsZero(string name)
    {
        var parameter = typeof(ParkingLotController).GetMethod(nameof(ParkingLotController.Nearby))!
            .GetParameters().Single(p => p.Name == name);

        Assert.That(parameter.IsDefined(typeof(BindRequiredAttribute), false), Is.True);
    }
}
