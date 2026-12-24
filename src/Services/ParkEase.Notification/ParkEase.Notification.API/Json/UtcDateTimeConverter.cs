using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ParkEase.Notification.API.Json;

/// <summary>
/// Writes every DateTime (and DateTime?) as UTC with a trailing "Z".
/// Values are read back from PostgreSQL as DateTimeKind.Unspecified (or Local,
/// under Npgsql's legacy timestamp behavior), which System.Text.Json would
/// otherwise serialize without "Z" — browsers then parse them as local time.
/// All timestamps in this service are stored as UTC, so Unspecified is treated
/// as UTC. Reading (request bodies) is left to the default behavior, and
/// nothing stored in the database is changed.
/// </summary>
public sealed class UtcDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetDateTime();

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(ToUtc(value));

    public static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc   => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _                  => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}

public static class UtcDateTimeMvcBuilderExtensions
{
    /// <summary>Registers <see cref="UtcDateTimeConverter"/> for all MVC JSON responses.</summary>
    public static IMvcBuilder AddUtcDateTimeConverter(this IMvcBuilder builder) =>
        builder.AddJsonOptions(opts =>
            opts.JsonSerializerOptions.Converters.Add(new UtcDateTimeConverter()));
}
