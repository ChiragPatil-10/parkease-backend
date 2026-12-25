using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using ParkEase.ParkingLot.Application.DTOs;
using ParkEase.ParkingLot.Application.Exceptions;
using ParkEase.ParkingLot.Application.Interfaces;

namespace ParkEase.ParkingLot.Infrastructure.Geocoding;

/// <summary>
/// Calls the free OpenStreetMap Nominatim API to geocode addresses.
/// Results are cached in Redis for 7 days — the same address always
/// returns the same coordinates, so there is no reason to call the API again.
///
/// Nominatim usage policy: https://operations.osmfoundation.org/policies/nominatim/
///   - Set a meaningful User-Agent (done via HttpClient configuration in DI)
///   - Max 1 request / second — enforced by the SemaphoreSlim below
/// </summary>
public sealed class NominatimService : INominatimService
{
    public const string UnavailableMessage =
        "We couldn't look up this address right now. Please try again in a moment.";

    private readonly HttpClient _http;
    private readonly IDistributedCache _cache;
    private readonly ILogger<NominatimService> _logger;

    // Nominatim allows 1 request per second. This holds for one instance of the service; more than one instance
    // needs a shared limit first (see docs/DEPLOYMENT.md).
    private static readonly SemaphoreSlim _throttle = new(1, 1);

    private static readonly DistributedCacheEntryOptions CacheOptions = new()
    {
        // Addresses don't move — cache for 7 days
        AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(7)
    };

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public NominatimService(
        HttpClient http,
        IDistributedCache cache,
        ILogger<NominatimService> logger)
    {
        _http   = http;
        _cache  = cache;
        _logger = logger;
    }

    public async Task<GeocodeResult?> GeocodeAsync(string address, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(address))
            return null;

        // ── 1. Normalise the key (trim, lower) ───────────────────────────
        var trimmed  = address.Trim();
        var cacheKey = $"geocode:{trimmed.ToLowerInvariant().Replace(" ", "_")}";

        // ── 2. Try Redis cache first ──────────────────────────────────────
        try
        {
            var cached = await _cache.GetStringAsync(cacheKey, ct);
            if (cached is not null)
            {
                var hit = JsonSerializer.Deserialize<GeocodeResult>(cached, JsonOpts);
                if (hit is not null)
                {
                    _logger.LogDebug("Nominatim cache HIT for '{Address}'", trimmed);
                    return hit;
                }
            }
        }
        catch (Exception ex)
        {
            // Redis down → fall through to live API, don't crash
            _logger.LogWarning(ex, "Redis unavailable during geocode cache lookup");
        }

        // ── 3. Throttle: max 1 req/sec to Nominatim ──────────────────────
        await _throttle.WaitAsync(ct);
        try
        {
            // Build URL — format=jsonv2 returns a cleaner response
            var url = $"https://nominatim.openstreetmap.org/search"
                    + $"?q={Uri.EscapeDataString(trimmed)}"
                    + $"&format=jsonv2&limit=1&addressdetails=0";

            _logger.LogInformation("Nominatim geocode request for '{Address}'", trimmed);

            HttpResponseMessage response;
            try
            {
                response = await _http.GetAsync(url, ct);
                response.EnsureSuccessStatusCode();
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // Down, too slow, or refused: not the address's fault.
                throw new ServiceUnavailableException(UnavailableMessage, ex);
            }

            var json = await response.Content.ReadAsStringAsync(ct);
            var results = JsonSerializer.Deserialize<List<NominatimResult>>(json, JsonOpts);

            if (results is null || results.Count == 0)
            {
                _logger.LogWarning("Nominatim returned no results for '{Address}'", trimmed);
                return null;
            }

            var first = results[0];

            if (!double.TryParse(first.Lat, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var lat) ||
                !double.TryParse(first.Lon, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var lon))
            {
                _logger.LogWarning("Nominatim returned unparseable coordinates for '{Address}'", trimmed);
                return null;
            }

            var result = new GeocodeResult(lat, lon, first.DisplayName ?? trimmed);

            // ── 4. Store in cache ─────────────────────────────────────────
            try
            {
                var serialised = JsonSerializer.Serialize(result, JsonOpts);
                await _cache.SetStringAsync(cacheKey, serialised, CacheOptions, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to store geocode result in Redis cache");
            }

            _logger.LogInformation(
                "Geocoded '{Address}' → ({Lat}, {Lon})", trimmed, lat, lon);

            return result;
        }
        finally
        {
            // Honour the 1 req/sec limit before releasing the semaphore
            await Task.Delay(TimeSpan.FromSeconds(1), CancellationToken.None);
            _throttle.Release();
        }
    }

    // ── Private model — maps Nominatim JSON response ──────────────────────

    private sealed class NominatimResult
    {
        [JsonPropertyName("lat")]
        public string? Lat { get; init; }

        [JsonPropertyName("lon")]
        public string? Lon { get; init; }

        [JsonPropertyName("display_name")]
        public string? DisplayName { get; init; }
    }
}
