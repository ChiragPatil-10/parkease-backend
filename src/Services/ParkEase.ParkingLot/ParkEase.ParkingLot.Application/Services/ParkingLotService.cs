using AutoMapper;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using ParkEase.ParkingLot.Application.DTOs;
using ParkEase.ParkingLot.Application.Exceptions;
using ParkEase.ParkingLot.Application.Interfaces;
using ParkEase.ParkingLot.Domain.Events;
using ParkEase.ParkingLot.Domain.Interfaces;

namespace ParkEase.ParkingLot.Application.Services;

public sealed class ParkingLotService : IParkingLotService
{
    private readonly IParkingLotRepository _repo;
    private readonly INominatimService     _geocoder;
    private readonly IDistributedCache     _cache;
    private readonly IEventPublisher       _events;
    private readonly IMapper               _mapper;
    private readonly IManagerNameResolver  _managerNames;
    private readonly ILotBookingsClient    _bookings;
    private readonly ILogger<ParkingLotService> _logger;

    private static readonly DistributedCacheEntryOptions CacheOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30)
    };

    public ParkingLotService(
        IParkingLotRepository repo,
        INominatimService     geocoder,
        IDistributedCache     cache,
        IEventPublisher       events,
        IMapper               mapper,
        IManagerNameResolver  managerNames,
        ILotBookingsClient    bookings,
        ILogger<ParkingLotService> logger)
    {
        _repo     = repo;
        _geocoder = geocoder;
        _cache    = cache;
        _events   = events;
        _mapper   = mapper;
        _managerNames = managerNames;
        _bookings = bookings;
        _logger   = logger;
    }

    public const string AddressNotFoundMessage =
        "We couldn't find this address on the map. Add more detail, such as the street, city and country.";

    public const string HasActiveBookingsMessage =
        "This lot has active bookings. Close the lot to stop new bookings, and delete it once they are finished.";
    public const string BookingsUnknownMessage =
        "We couldn't check this lot's bookings right now. Please try again in a moment.";

    // ── CRUD ──────────────────────────────────────────────────────────────

    public async Task<LotResponse> CreateAsync(
        Guid managerId, CreateLotRequest req, CancellationToken ct = default)
    {
        // ── Step 1: Geocode address → lat/lng via Nominatim ───────────────
        var geo = await _geocoder.GeocodeAsync(req.Address, ct);

        if (geo is null)
            throw new ArgumentException(AddressNotFoundMessage); // 400: the address is the problem, not a conflict

        _logger.LogInformation(
            "Address '{Address}' resolved to ({Lat}, {Lng})",
            req.Address, geo.Latitude, geo.Longitude);

        // ── Step 2: Create the domain entity with resolved coordinates ────
        var lot = Domain.Entities.ParkingLotEntity.Create(
            req.Name,
            req.Address,
            req.City,
            geo.Latitude,
            geo.Longitude,
            req.TotalSpots,
            req.MinPricePerHour,
            req.MaxPricePerHour,
            req.OpenTime,
            req.CloseTime,
            managerId,
            req.Description);

        lot.Approve("Auto-approved: manager account is verified.");

        await _repo.AddAsync(lot, ct);

        _logger.LogInformation(
            "Parking lot {LotId} created and auto-approved for manager {ManagerId} at ({Lat}, {Lng})",
            lot.LotId, managerId, lot.Latitude, lot.Longitude);

        // ── NEW: publish LotApprovedEvent (auto-approval on create) ───────
        await _events.PublishAsync(
            new LotApprovedEvent(lot.LotId, lot.ManagerId, lot.Name, DateTime.UtcNow), ct);

        return _mapper.Map<LotResponse>(lot);
    }

    public async Task<LotResponse> GetByIdAsync(Guid lotId, CancellationToken ct = default)
    {
        var lot = await GetOrThrowAsync(lotId, ct);
        return _mapper.Map<LotResponse>(lot);
    }

    public async Task<LotResponse> UpdateAsync(
        Guid lotId, Guid requesterId, UpdateLotRequest req, CancellationToken ct = default)
    {
        var lot = await GetOrThrowAsync(lotId, ct);
        EnsureOwnership(lot, requesterId);

        double latitude  = lot.Latitude;
        double longitude = lot.Longitude;

        if (!string.Equals(lot.Address, req.Address, StringComparison.OrdinalIgnoreCase))
        {
            var geo = await _geocoder.GeocodeAsync(req.Address, ct);
            if (geo is null)
                throw new ArgumentException(AddressNotFoundMessage);

            latitude  = geo.Latitude;
            longitude = geo.Longitude;

            _logger.LogInformation(
                "Updated address '{Address}' resolved to ({Lat}, {Lng})",
                req.Address, latitude, longitude);
        }

        // Bookings change AvailableSpots at any moment, so the edit is applied to the latest row.
        lot = await ModifyOrThrowAsync(lotId, l => l.Update(
            req.Name, req.Address, req.City,
            latitude, longitude,
            req.TotalSpots, req.MinPricePerHour, req.MaxPricePerHour,
            req.OpenTime, req.CloseTime, req.Description), ct);

        await InvalidateAvailabilityCacheAsync(lotId);

        return _mapper.Map<LotResponse>(lot);
    }

    public async Task DeleteAsync(
        Guid lotId, Guid requesterId, bool isAdmin, CancellationToken ct = default)
    {
        var lot = await GetOrThrowAsync(lotId, ct);

        if (!isAdmin)
            EnsureOwnership(lot, requesterId);

        // Drivers who paid for a spot here, or are parked here, must be able to finish first.
        int active;
        try
        {
            active = await _bookings.CountActiveAsync(lotId, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            throw new ServiceUnavailableException(BookingsUnknownMessage, ex);
        }

        if (active > 0)
            throw new InvalidOperationException(HasActiveBookingsMessage);

        await ModifyOrThrowAsync(lotId, l => l.Archive(), ct);
        await InvalidateAvailabilityCacheAsync(lotId);

        _logger.LogInformation("Parking lot {LotId} deleted (archived) by {RequesterId}", lotId, requesterId);
    }

    // ── Status ────────────────────────────────────────────────────────────

    public async Task<LotResponse> ToggleOpenAsync(
        Guid lotId, Guid managerId, CancellationToken ct = default)
    {
        var lot = await GetOrThrowAsync(lotId, ct);
        EnsureOwnership(lot, managerId);

        lot = await ModifyOrThrowAsync(lotId, l => l.ToggleOpen(), ct);

        return _mapper.Map<LotResponse>(lot);
    }

    public async Task<LotResponse> ApproveAsync(
        Guid lotId, ApproveLotRequest req, CancellationToken ct = default)
    {
        var lot = await GetOrThrowAsync(lotId, ct);

        lot.Approve(req.Feedback);
        await _repo.UpdateAsync(lot, ct);

        await _events.PublishAsync(
            new LotApprovedEvent(lot.LotId, lot.ManagerId, lot.Name, DateTime.UtcNow), ct);

        return _mapper.Map<LotResponse>(lot);
    }

    public async Task<LotResponse> RejectAsync(
        Guid lotId, RejectLotRequest req, CancellationToken ct = default)
    {
        // Trim / empty -> null / max 500 (ArgumentException -> 400) before touching the DB.
        var feedback = Domain.Entities.ParkingLotEntity.NormalizeFeedback(req?.Feedback);

        var lot = await GetOrThrowAsync(lotId, ct);

        lot.Reject(feedback);   // Pending only; otherwise InvalidOperationException -> 409
        await _repo.UpdateAsync(lot, ct);

        await _events.PublishAsync(
            new LotRejectedEvent(lot.LotId, lot.ManagerId, lot.Name, lot.ApprovalFeedback, DateTime.UtcNow), ct);

        _logger.LogInformation("Parking lot {LotId} rejected", lot.LotId);

        return _mapper.Map<LotResponse>(lot);
    }

    // ── Queries ───────────────────────────────────────────────────────────

    public async Task<IEnumerable<LotResponse>> GetByManagerAsync(
        Guid managerId, CancellationToken ct = default)
    {
        var lots = await _repo.GetByManagerAsync(managerId, ct);
        return _mapper.Map<IEnumerable<LotResponse>>(lots);
    }

    public async Task<IEnumerable<LotResponse>> GetPendingAsync(CancellationToken ct = default)
    {
        var lots = await _repo.GetPendingAsync(ct);
        return await WithManagerNamesAsync(_mapper.Map<List<LotResponse>>(lots), ct);
    }

    public async Task<PagedResponse<LotResponse>> GetAllAsync(
        int page, int pageSize, CancellationToken ct = default)
    {
        page     = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var (items, total) = await _repo.GetAllAsync(page, pageSize, ct);

        return new PagedResponse<LotResponse>(
            await WithManagerNamesAsync(_mapper.Map<List<LotResponse>>(items), ct),
            total, page, pageSize,
            (int)Math.Ceiling(total / (double)pageSize));
    }

    /// <summary>
    /// Admin lists only: fills ManagerName from Auth, one lookup per DISTINCT manager.
    /// Drivers never see manager names, so no other endpoint calls this.
    /// </summary>
    private async Task<List<LotResponse>> WithManagerNamesAsync(
        List<LotResponse> lots, CancellationToken ct)
    {
        if (lots.Count == 0)
            return lots;

        var names = await _managerNames.ResolveAsync(lots.Select(l => l.ManagerId).Distinct(), ct);

        return lots
            .Select(l => names.TryGetValue(l.ManagerId, out var name) && !string.IsNullOrWhiteSpace(name)
                ? l with { ManagerName = name }
                : l)
            .ToList();
    }

    public async Task<PagedResponse<LotResponse>> SearchByCityAsync(
        SearchLotsRequest req, CancellationToken ct = default)
    {
        var (items, total) = await _repo.SearchByCityAsync(
            req.City.Trim().ToLowerInvariant(),
            req.MinPrice, req.MaxPrice,
            req.Page, req.PageSize, ct);

        return new PagedResponse<LotResponse>(
            _mapper.Map<IEnumerable<LotResponse>>(items),
            total, req.Page, req.PageSize,
            (int)Math.Ceiling(total / (double)req.PageSize));
    }

    /// <summary>
    /// Nearby search flow:
    ///   1. Compute a bounding box from driver GPS + radius
    ///   2. DB query fetches candidates (cheap rectangular filter)
    ///   3. Haversine in C# gives exact distances (only runs on the small candidate set)
    ///   4. Filter: IsOpen=true, AvailableSpots>0, distance ≤ radiusKm
    ///   5. Sort ascending by distance, return top 10
    /// </summary>
    public async Task<IEnumerable<NearbyLotResponse>> SearchNearbyAsync(
        NearbyLotsRequest req, CancellationToken ct = default)
    {
        var (minLat, maxLat, minLng, maxLng) =
            ComputeBoundingBox(req.Latitude, req.Longitude, req.RadiusKm);

        var candidates = await _repo.GetByBoundingBoxAsync(
            minLat, maxLat, minLng, maxLng,
            req.MinPrice, req.MaxPrice, ct);

        var results = candidates
            .Select(lot => new
            {
                Lot      = lot,
                Distance = Haversine(req.Latitude, req.Longitude, lot.Latitude, lot.Longitude)
            })
            .Where(x => x.Distance <= req.RadiusKm)
            .Where(x => x.Lot.IsOpen && x.Lot.AvailableSpots > 0)
            .OrderBy(x => x.Distance)
            .Take(10)
            .Select(x =>
            {
                var dto = _mapper.Map<NearbyLotResponse>(x.Lot);
                return dto with { DistanceKm = Math.Round(x.Distance, 2) };
            })
            .ToList();

        _logger.LogInformation(
            "Nearby search at ({Lat},{Lng}) r={Radius}km → {Count} result(s)",
            req.Latitude, req.Longitude, req.RadiusKm, results.Count);

        return results;
    }

    // ── Availability ──────────────────────────────────────────────────────

    public async Task<int> DecrementAvailableAsync(Guid lotId, CancellationToken ct = default)
    {
        var lot = await ModifyOrThrowAsync(lotId, l => l.DecrementAvailable(), ct);

        // ── NEW: publish availability change so Booking saga can react ────
        await _events.PublishAsync(
            new LotAvailabilityUpdatedEvent(
                lot.LotId,
                lot.AvailableSpots,
                lot.TotalSpots,
                "DECREMENT",
                DateTime.UtcNow), ct);

        await InvalidateAvailabilityCacheAsync(lotId);

        return lot.AvailableSpots;
    }

    public async Task<int> IncrementAvailableAsync(Guid lotId, CancellationToken ct = default)
    {
        var lot = await ModifyOrThrowAsync(lotId, l => l.IncrementAvailable(), ct);

        // ── NEW: publish availability change so Booking saga can react ────
        await _events.PublishAsync(
            new LotAvailabilityUpdatedEvent(
                lot.LotId,
                lot.AvailableSpots,
                lot.TotalSpots,
                "INCREMENT",
                DateTime.UtcNow), ct);

        await InvalidateAvailabilityCacheAsync(lotId);

        return lot.AvailableSpots;
    }

    public async Task<int> SetSpotCountsAsync(
        Guid lotId, int total, int available, CancellationToken ct = default)
    {
        var before  = 0;
        var changed = false;
        var lot = await ModifyOrThrowAsync(lotId, l =>
        {
            before  = l.AvailableSpots;
            changed = l.SetSpotCounts(total, available);
        }, ct);

        if (!changed)
            return lot.AvailableSpots;

        await _events.PublishAsync(
            new LotAvailabilityUpdatedEvent(
                lot.LotId,
                lot.AvailableSpots,
                lot.TotalSpots,
                available < before ? "DECREMENT" : available > before ? "INCREMENT" : "TOTAL",
                DateTime.UtcNow), ct);

        await InvalidateAvailabilityCacheAsync(lotId);

        return lot.AvailableSpots;
    }

    // ── Private helpers ───────────────────────────────────────────────────

    private async Task<Domain.Entities.ParkingLotEntity> GetOrThrowAsync(
        Guid lotId, CancellationToken ct)
        => await _repo.GetByIdAsync(lotId, ct)
           ?? throw new KeyNotFoundException($"Parking lot '{lotId}' not found.");

    private async Task<Domain.Entities.ParkingLotEntity> ModifyOrThrowAsync(
        Guid lotId, Action<Domain.Entities.ParkingLotEntity> change, CancellationToken ct)
        => await _repo.ModifyAsync(lotId, change, ct)
           ?? throw new KeyNotFoundException($"Parking lot '{lotId}' not found.");

    private static void EnsureOwnership(
        Domain.Entities.ParkingLotEntity lot, Guid requesterId)
    {
        if (lot.ManagerId != requesterId)
            throw new NotOwnerException("You do not own this parking lot.");
    }

    /// <summary>
    /// Approximates a square bounding box around a point.
    /// The Haversine pass afterwards trims it to the true circle.
    /// </summary>
    private static (double MinLat, double MaxLat, double MinLng, double MaxLng)
        ComputeBoundingBox(double lat, double lng, double radiusKm)
    {
        const double EarthRadius = 6371.0;
        var deltaLat = radiusKm / EarthRadius * (180.0 / Math.PI);
        var deltaLng = radiusKm / (EarthRadius * Math.Cos(lat * Math.PI / 180.0))
                     * (180.0 / Math.PI);

        return (lat - deltaLat, lat + deltaLat, lng - deltaLng, lng + deltaLng);
    }

    /// <summary>Haversine great-circle distance in kilometres.</summary>
    private static double Haversine(double lat1, double lng1, double lat2, double lng2)
    {
        const double R = 6371.0;
        var dLat = (lat2 - lat1) * Math.PI / 180.0;
        var dLng = (lng2 - lng1) * Math.PI / 180.0;

        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
              + Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0)
              * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);

        return R * 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1.0 - a));
    }

    private async Task InvalidateAvailabilityCacheAsync(Guid lotId)
    {
        try { await _cache.RemoveAsync($"lot:available:{lotId}"); }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis invalidation failed for lot {LotId}", lotId);
        }
    }
}