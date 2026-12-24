using System.Reflection;
using System.Text.Json;
using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ParkEase.Booking.API.Json;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Mappings;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;

namespace ParkEase.Booking.Tests;

[TestFixture]
public class UtcDateTimeSerializationTests
{
    private JsonSerializerOptions _mvcJson = null!;
    private IMapper               _mapper  = null!;

    [SetUp]
    public void SetUp()
    {
        // Same registration Program.cs uses, resolved the way MVC resolves it.
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddControllers().AddUtcDateTimeConverter();
        _mvcJson = services.BuildServiceProvider()
            .GetRequiredService<IOptions<JsonOptions>>()
            .Value.JsonSerializerOptions;

        _mapper = new MapperConfiguration(
            cfg => cfg.AddProfile<BookingProfile>(), NullLoggerFactory.Instance).CreateMapper();
    }

    // ── Converter ────────────────────────────────────────────────────────────

    private static readonly JsonSerializerOptions ConverterOnly =
        new() { Converters = { new UtcDateTimeConverter() } };

    private static string Serialize(DateTime value) =>
        JsonSerializer.Serialize(value, ConverterOnly);

    [Test]
    public void Converter_Utc_IsWrittenWithZ() =>
        Assert.That(Serialize(new DateTime(2026, 10, 24, 10, 45, 0, DateTimeKind.Utc)),
            Is.EqualTo("\"2026-10-24T10:45:00Z\""));

    [Test]
    public void Converter_Unspecified_IsTreatedAsUtc_AndNotShifted() =>
        Assert.That(Serialize(new DateTime(2026, 10, 24, 10, 45, 0, DateTimeKind.Unspecified)),
            Is.EqualTo("\"2026-10-24T10:45:00Z\""));

    [Test]
    public void Converter_Local_IsConvertedToUtc()
    {
        var local    = new DateTime(2026, 10, 24, 10, 45, 0, DateTimeKind.Local);
        var expected = local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");

        Assert.That(Serialize(local), Is.EqualTo($"\"{expected}\""));
    }

    [Test]
    public void Converter_KeepsFractionalSeconds() =>
        Assert.That(Serialize(new DateTime(2026, 10, 24, 10, 22, 19, DateTimeKind.Unspecified).AddTicks(110638)),
            Is.EqualTo("\"2026-10-24T10:22:19.0110638Z\""));

    [Test]
    public void Converter_Nullable_WritesNullAndValue()
    {
        Assert.Multiple(() =>
        {
            Assert.That(JsonSerializer.Serialize((DateTime?)null, ConverterOnly), Is.EqualTo("null"));
            Assert.That(JsonSerializer.Serialize(
                (DateTime?)new DateTime(2026, 10, 24, 10, 45, 0, DateTimeKind.Unspecified), ConverterOnly),
                Is.EqualTo("\"2026-10-24T10:45:00Z\""));
        });
    }

    [Test]
    public void Converter_Read_IsUnchanged_AndRoundTrips()
    {
        var withZ    = JsonSerializer.Deserialize<DateTime>("\"2026-10-24T10:45:00Z\"", ConverterOnly);
        var withoutZ = JsonSerializer.Deserialize<DateTime>("\"2026-10-24T10:45:00\"", ConverterOnly);

        Assert.Multiple(() =>
        {
            Assert.That(withZ.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(withoutZ.Kind, Is.EqualTo(DateTimeKind.Unspecified));
            Assert.That(JsonSerializer.Serialize(withoutZ, ConverterOnly), Is.EqualTo("\"2026-10-24T10:45:00Z\""));
        });
    }

    // ── BookingResponse ──────────────────────────────────────────────────────

    private static BookingEntity NewBooking(DateTime startTime) =>
        BookingEntity.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            VehicleType.FourWheeler, startTime, 20m, "idem-key-1");

    private string SerializeResponse(BookingEntity entity) =>
        JsonSerializer.Serialize(
            ApiResponse<BookingResponse>.Ok(_mapper.Map<BookingResponse>(entity)), _mvcJson);

    private static JsonElement Data(string json) =>
        JsonDocument.Parse(json).RootElement.GetProperty("data");

    [Test]
    public void CreatePath_StartTimeWithZ_AllTimesEndWithZ()
    {
        var json = Data(SerializeResponse(
            NewBooking(new DateTime(2026, 10, 24, 10, 45, 0, DateTimeKind.Utc))));

        Assert.Multiple(() =>
        {
            Assert.That(json.GetProperty("startTime").GetString(), Is.EqualTo("2026-10-24T10:45:00Z"));
            Assert.That(json.GetProperty("createdAt").GetString(), Does.EndWith("Z"));
            Assert.That(json.GetProperty("updatedAt").GetString(), Does.EndWith("Z"));
            Assert.That(json.GetProperty("endTime").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public void CreatePath_RequestBodyStartTimeWithoutZ_IsStillReturnedWithZ_AndNotShifted()
    {
        // The request binder leaves "...T10:45:00" as DateTimeKind.Unspecified.
        var body = "{\"lotId\":\"" + Guid.NewGuid() + "\",\"spotId\":\"" + Guid.NewGuid() +
                   "\",\"vehicleId\":\"" + Guid.NewGuid() + "\",\"startTime\":\"2026-10-24T10:45:00\"," +
                   "\"totalAmount\":20,\"idempotencyKey\":\"k\"}";
        var request = JsonSerializer.Deserialize<CreateBookingRequest>(body, _mvcJson)!;
        Assert.That(request.StartTime.Kind, Is.EqualTo(DateTimeKind.Unspecified));

        var json = Data(SerializeResponse(NewBooking(request.StartTime)));

        Assert.That(json.GetProperty("startTime").GetString(), Is.EqualTo("2026-10-24T10:45:00Z"));
    }

    /// <summary>What EF returns for a booking read back under legacy timestamp behavior.</summary>
    private static BookingEntity AsReadFromDatabase(BookingEntity entity)
    {
        void Set(string name, DateTime value) =>
            typeof(BookingEntity).GetProperty(name, BindingFlags.Public | BindingFlags.Instance)!
                .SetValue(entity, DateTime.SpecifyKind(value, DateTimeKind.Unspecified));

        Set(nameof(BookingEntity.StartTime), entity.StartTime);
        Set(nameof(BookingEntity.CreatedAt), entity.CreatedAt);
        Set(nameof(BookingEntity.UpdatedAt), entity.UpdatedAt);
        Set(nameof(BookingEntity.EndTime), new DateTime(2026, 10, 24, 10, 23, 20));
        return entity;
    }

    [Test]
    public void GetPath_ValuesReadFromDatabase_AllTimesEndWithZ()
    {
        var entity = AsReadFromDatabase(
            NewBooking(new DateTime(2026, 10, 24, 10, 45, 0, DateTimeKind.Utc)));
        Assert.That(entity.StartTime.Kind, Is.EqualTo(DateTimeKind.Unspecified));

        var json = Data(SerializeResponse(entity));

        Assert.Multiple(() =>
        {
            Assert.That(json.GetProperty("startTime").GetString(), Is.EqualTo("2026-10-24T10:45:00Z"));
            Assert.That(json.GetProperty("endTime").GetString(), Is.EqualTo("2026-10-24T10:23:20Z"));
            Assert.That(json.GetProperty("createdAt").GetString(), Does.EndWith("Z"));
            Assert.That(json.GetProperty("updatedAt").GetString(), Does.EndWith("Z"));
        });
    }

    [Test]
    public void CreateAndGetPaths_ProduceIdenticalTimeStrings()
    {
        var entity     = NewBooking(new DateTime(2026, 10, 24, 10, 45, 0, DateTimeKind.Utc));
        var createJson = Data(SerializeResponse(entity));

        var getJson = Data(SerializeResponse(AsReadFromDatabase(entity)));

        Assert.Multiple(() =>
        {
            Assert.That(getJson.GetProperty("startTime").GetString(), Is.EqualTo(createJson.GetProperty("startTime").GetString()));
            Assert.That(getJson.GetProperty("createdAt").GetString(), Is.EqualTo(createJson.GetProperty("createdAt").GetString()));
        });
    }

    [Test]
    public void WithoutTheConverter_GetPath_WouldLackZ()
    {
        // Control: proves the assertions above are meaningful.
        var entity = AsReadFromDatabase(
            NewBooking(new DateTime(2026, 10, 24, 10, 45, 0, DateTimeKind.Utc)));

        var json = JsonSerializer.Serialize(
            ApiResponse<BookingResponse>.Ok(_mapper.Map<BookingResponse>(entity)),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.That(Data(json).GetProperty("startTime").GetString(), Does.Not.EndWith("Z"));
    }
}
