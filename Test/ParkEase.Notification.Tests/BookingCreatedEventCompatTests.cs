using System.Text.Json;
using ParkEase.Booking.Domain.Events;

namespace ParkEase.Notification.Tests;

/// <summary>
/// An in-flight BookingCreatedEvent published by an older Booking build has no LotName or
/// SpotNumber. It must still deserialize (these are trailing optional properties).
/// </summary>
[TestFixture]
public class BookingCreatedEventCompatTests
{
    private const string OldJson = """
        {
          "BookingId": "11111111-2222-3333-4444-555555555555",
          "DriverId":  "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
          "LotId":     "22222222-2222-2222-2222-222222222222",
          "SpotId":    "33333333-3333-3333-3333-333333333333",
          "VehicleType": 1,
          "TotalAmount": 120.5,
          "OccurredAt": "2026-11-02T10:00:00Z"
        }
        """;

    private const string NewJson = """
        {
          "BookingId": "11111111-2222-3333-4444-555555555555",
          "DriverId":  "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
          "LotId":     "22222222-2222-2222-2222-222222222222",
          "SpotId":    "33333333-3333-3333-3333-333333333333",
          "VehicleType": 1,
          "TotalAmount": 120.5,
          "OccurredAt": "2026-11-02T10:00:00Z",
          "LotName": "Whitefield Central Lot",
          "SpotNumber": "A-02"
        }
        """;

    [Test]
    public void OldMessage_WithoutLotNameAndSpotNumber_Deserializes_SystemTextJson()
    {
        var e = JsonSerializer.Deserialize<BookingCreatedEvent>(OldJson)!;

        Assert.That(e.TotalAmount, Is.EqualTo(120.5m));
        Assert.That(e.LotName, Is.Null);
        Assert.That(e.SpotNumber, Is.Null);
    }

    [Test]
    public void OldMessage_WithoutLotNameAndSpotNumber_Deserializes_Newtonsoft()
    {
        // MassTransit's default serializer is Newtonsoft-based.
        var e = Newtonsoft.Json.JsonConvert.DeserializeObject<BookingCreatedEvent>(OldJson)!;

        Assert.That(e.TotalAmount, Is.EqualTo(120.5m));
        Assert.That(e.LotName, Is.Null);
        Assert.That(e.SpotNumber, Is.Null);
    }

    [Test]
    public void NewMessage_CarriesLotNameAndSpotNumber()
    {
        var e = Newtonsoft.Json.JsonConvert.DeserializeObject<BookingCreatedEvent>(NewJson)!;

        Assert.That(e.LotName, Is.EqualTo("Whitefield Central Lot"));
        Assert.That(e.SpotNumber, Is.EqualTo("A-02"));
    }
}
