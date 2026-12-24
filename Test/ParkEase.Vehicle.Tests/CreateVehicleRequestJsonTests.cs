using System.Text.Json;
using ParkEase.Vehicle.Application.DTOs;
using ParkEase.Vehicle.Domain.Enums;

namespace ParkEase.Vehicle.Tests;

/// <summary>The vehicle type can be sent by name or by number (BE-021).</summary>
[TestFixture]
public class CreateVehicleRequestJsonTests
{
    private static CreateVehicleRequest? Read(string type) => JsonSerializer.Deserialize<CreateVehicleRequest>(
        $$"""{"plateNumber":"KA05AB1234","vehicleType":{{type}},"make":"Hyundai","model":"Creta"}""",
        new JsonSerializerOptions(JsonSerializerDefaults.Web));

    [TestCase(VehicleType.TwoWheeler)]
    [TestCase(VehicleType.FourWheeler)]
    [TestCase(VehicleType.Heavy)]
    public void NameAndNumber_AreBothAccepted(VehicleType type)
    {
        Assert.Multiple(() =>
        {
            Assert.That(Read($"\"{type}\"")!.VehicleType, Is.EqualTo(type));
            Assert.That(Read(((int)type).ToString())!.VehicleType, Is.EqualTo(type));
        });
    }

    [Test]
    public void AnUnknownName_IsRefused()
        => Assert.Throws<JsonException>(() => Read("\"Spaceship\""));
}
