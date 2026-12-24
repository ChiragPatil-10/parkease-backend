using System.Text.Json;
using AutoMapper;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using ParkEase.Spot.Application.DTOs;
using ParkEase.Spot.Application.Exceptions;
using ParkEase.Spot.Application.Interfaces;
using ParkEase.Spot.Domain.Entities;
using ParkEase.Spot.Domain.Enums;
using ParkEase.Spot.Domain.Events;
using ParkEase.Spot.Domain.Interfaces;

namespace ParkEase.Spot.Application.Services;

public sealed class SpotService : ISpotService
{
    private readonly ISpotRepository      _repo;
    private readonly IAuditLogRepository  _audit;
    private readonly ILotServiceClient    _lotClient;
    private readonly IDistributedCache    _cache;
    private readonly IEventPublisher      _events;
    private readonly IMapper              _mapper;
    private readonly ILogger<SpotService> _logger;

    private static readonly DistributedCacheEntryOptions CountCacheOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(15)
    };

    public SpotService(
        ISpotRepository      repo,
        IAuditLogRepository  audit,
        ILotServiceClient    lotClient,
        IDistributedCache    cache,
        IEventPublisher      events,
        IMapper              mapper,
        ILogger<SpotService> logger)
    {
        _repo      = repo;
        _audit     = audit;
        _lotClient = lotClient;
        _cache     = cache;
        _events    = events;
        _mapper    = mapper;
        _logger    = logger;
    }

    // ── Create ─────────────────────────────────────────────────────────────────

    public async Task<SpotResponse> CreateAsync(
        Guid requesterId, CreateSpotRequest req, string? ipAddress, CancellationToken ct = default)
    {
        var lot = await ValidateLotAsync(req.LotId, requesterId, ct);

        var spot = ParkingSpot.Create(
            req.LotId,
            lot.ManagerId,
            req.SpotNumber,
            req.Floor,
            req.SpotType,
            req.VehicleType,
            req.IsEvCharging,
            req.IsHandicapped,
            req.PricePerHour);

        await _repo.AddAsync(spot, ct);
        await InvalidateCountCacheAsync(spot.LotId);
        await TrySyncLotCountsAsync(spot.LotId);

        await _events.PublishAsync(
            new SpotCreatedEvent(spot.SpotId, spot.LotId, spot.ManagerId, DateTime.UtcNow), ct);

        _logger.LogInformation("Spot {SpotId} created in lot {LotId}", spot.SpotId, spot.LotId);

        return _mapper.Map<SpotResponse>(spot);
    }

    public async Task<IEnumerable<SpotResponse>> BulkCreateAsync(
        Guid requesterId, BulkCreateSpotRequest req, string? ipAddress, CancellationToken ct = default)
    {
        var lot = await ValidateLotAsync(req.LotId, requesterId, ct);

        var spots = req.Spots.Select(item => ParkingSpot.Create(
            req.LotId,
            lot.ManagerId,
            item.SpotNumber,
            item.Floor,
            item.SpotType,
            item.VehicleType,
            item.IsEvCharging,
            item.IsHandicapped,
            item.PricePerHour)).ToList();

        await _repo.AddRangeAsync(spots, ct);
        await InvalidateCountCacheAsync(req.LotId);
        await TrySyncLotCountsAsync(req.LotId);

        foreach (var spot in spots)
        {
            await _events.PublishAsync(
                new SpotCreatedEvent(spot.SpotId, spot.LotId, spot.ManagerId, DateTime.UtcNow), ct);
        }

        _logger.LogInformation("Bulk created {Count} spots in lot {LotId}", spots.Count, req.LotId);

        return _mapper.Map<IEnumerable<SpotResponse>>(spots);
    }

    // ── Read ───────────────────────────────────────────────────────────────────

    public async Task<SpotResponse> GetByIdAsync(Guid spotId, CancellationToken ct = default)
    {
        var spot = await GetOrThrowAsync(spotId, ct);
        return _mapper.Map<SpotResponse>(spot);
    }

    public async Task<IEnumerable<SpotResponse>> GetByLotIdAsync(Guid lotId, CancellationToken ct = default)
    {
        var spots = await _repo.GetByLotIdAsync(lotId, ct);
        return _mapper.Map<IEnumerable<SpotResponse>>(spots);
    }

    public async Task<IEnumerable<SpotResponse>> GetAvailableAsync(
        Guid         lotId,
        SpotType?    spotType,
        VehicleType? vehicleType,
        bool?        isEV,
        bool?        isHandicapped,
        CancellationToken ct = default)
    {
        var spots = await _repo.GetAvailableAsync(lotId, spotType, vehicleType, isEV, isHandicapped, ct);
        return _mapper.Map<IEnumerable<SpotResponse>>(spots);
    }

    public async Task<int> GetAvailableCountAsync(Guid lotId, CancellationToken ct = default)
    {
        var cacheKey = $"spots:count:{lotId}";

        try
        {
            var cached = await _cache.GetStringAsync(cacheKey, ct);
            if (cached is not null && int.TryParse(cached, out var cachedCount))
                return cachedCount;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis read failed for count cache key {Key}", cacheKey);
        }

        var count = await _repo.GetAvailableCountAsync(lotId, ct);

        try
        {
            await _cache.SetStringAsync(cacheKey, count.ToString(), CountCacheOptions, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis write failed for count cache key {Key}", cacheKey);
        }

        return count;
    }

    // ── Update ─────────────────────────────────────────────────────────────────

    public async Task<SpotResponse> UpdateAsync(
        Guid spotId, Guid requesterId, bool isAdmin,
        UpdateSpotRequest req, string? ipAddress, CancellationToken ct = default)
    {
        var spot = await GetOrThrowAsync(spotId, ct);
        if (!isAdmin) EnsureOwnership(spot, requesterId);

        var before = Snapshot(spot);
        spot.Update(req.SpotType, req.VehicleType, req.IsEvCharging, req.IsHandicapped, req.PricePerHour, req.Floor);

        await _repo.UpdateAsync(spot, ct);

        var log = SpotAuditLog.Create(requesterId, "UPDATE_SPOT", spot.SpotId, before, Snapshot(spot), ipAddress);
        await _audit.AddAsync(log, ct);

        return _mapper.Map<SpotResponse>(spot);
    }

    public async Task<SpotResponse> UpdatePriceAsync(
        Guid spotId, Guid requesterId, bool isAdmin,
        decimal pricePerHour, string? ipAddress, CancellationToken ct = default)
    {
        var spot = await GetOrThrowAsync(spotId, ct);
        if (!isAdmin) EnsureOwnership(spot, requesterId);

        var before = Snapshot(spot);
        spot.Update(spot.SpotType, spot.VehicleType, spot.IsEvCharging, spot.IsHandicapped, pricePerHour, spot.Floor);
        var after = Snapshot(spot);

        await _repo.UpdateAsync(spot, ct);

        var log = SpotAuditLog.Create(requesterId, "UPDATE_SPOT_PRICE", spot.SpotId, before, after, ipAddress);
        await _audit.AddAsync(log, ct);

        return _mapper.Map<SpotResponse>(spot);
    }

    // ── Delete ─────────────────────────────────────────────────────────────────

    public async Task DeleteAsync(
        Guid spotId, Guid requesterId, bool isAdmin, string? ipAddress, CancellationToken ct = default)
    {
        var spot = await GetOrThrowAsync(spotId, ct);
        if (!isAdmin) EnsureOwnership(spot, requesterId);

        if (spot.Status != SpotStatus.Available)
            throw new InvalidOperationException("Cannot delete a spot that is not Available.");

        var before = Snapshot(spot);

        await _repo.DeleteAsync(spot, ct);
        await InvalidateCountCacheAsync(spot.LotId);
        await TrySyncLotCountsAsync(spot.LotId);

        var log = SpotAuditLog.Create(requesterId, "DELETE_SPOT", spotId, before, null, ipAddress);
        await _audit.AddAsync(log, ct);

        await _events.PublishAsync(
            new SpotDeletedEvent(spot.SpotId, spot.LotId, spot.ManagerId, DateTime.UtcNow), ct);
    }

    // ── Status Transitions ─────────────────────────────────────────────────────

    public async Task<SpotResponse> ReserveAsync(
        Guid spotId, Guid actorId, Guid? bookingId, string? ipAddress, CancellationToken ct = default)
    {
        var holder = NormalizeBookingId(bookingId);
        var spot   = await GetOrThrowAsync(spotId, ct);
        var before = Snapshot(spot);

        // Throws when another booking (or an unknown holder) has the spot. Returns false when this very
        // booking already holds it: a retry of a Reserve that was committed but whose reply was lost.
        if (!spot.Reserve(holder))
        {
            _logger.LogInformation(
                "Spot {SpotId} is already reserved by booking {BookingId}; treating Reserve as an idempotent success.",
                spotId, holder);
            return _mapper.Map<SpotResponse>(spot);
        }

        await _repo.UpdateAsync(spot, ct);

        // The status change is committed. Everything below must still run when the caller's deadline has
        // fired (the request token is cancelled then), otherwise a Reserved spot is left with no audit row,
        // no event and no lot count change. So it uses its own short-lived token instead of ct.
        using var postCommit = StartPostCommitWork();
        var pct = postCommit.Token;

        await InvalidateCountCacheAsync(spot.LotId);

        var log = SpotAuditLog.Create(actorId, "RESERVE_SPOT", spotId, before, Snapshot(spot), ipAddress);
        await _audit.AddAsync(log, pct);

        await _events.PublishAsync(
            new SpotReservedEvent(spot.SpotId, spot.LotId, actorId, DateTime.UtcNow), pct);

        await TrySyncLotCountsAsync(spot.LotId);

        return _mapper.Map<SpotResponse>(spot);
    }

    public async Task<SpotResponse> OccupyAsync(
        Guid spotId, Guid actorId, Guid? bookingId, string? ipAddress, CancellationToken ct = default)
    {
        var spot = await GetOrThrowAsync(spotId, ct);
        var before = Snapshot(spot);

        // Throws when another booking holds the spot. False means this booking already occupies it:
        // a retry of an Occupy that was committed but whose reply was lost.
        if (!spot.Occupy(NormalizeBookingId(bookingId)))
            return _mapper.Map<SpotResponse>(spot);

        await _repo.UpdateAsync(spot, ct);
        await InvalidateCountCacheAsync(spot.LotId);

        var log = SpotAuditLog.Create(actorId, "OCCUPY_SPOT", spotId, before, Snapshot(spot), ipAddress);
        await _audit.AddAsync(log, ct);

        await _events.PublishAsync(
            new SpotOccupiedEvent(spot.SpotId, spot.LotId, actorId, DateTime.UtcNow), ct);

        // The lot's counts do not change: Reserved -> Occupied leaves the spot unavailable.

        return _mapper.Map<SpotResponse>(spot);
    }

    public async Task<SpotReleaseResult> ReleaseAsync(
        Guid spotId, Guid actorId, Guid? bookingId, string? ipAddress, CancellationToken ct = default)
    {
        var caller = NormalizeBookingId(bookingId);
        var spot   = await GetOrThrowAsync(spotId, ct);

        // Already free: success, and the lot count is not touched (a second release must never count twice).
        if (spot.Status == SpotStatus.Available)
        {
            _logger.LogInformation("Release of spot {SpotId} ignored: it is already Available.", spotId);
            return new SpotReleaseResult(SpotReleaseOutcome.AlreadyAvailable, _mapper.Map<SpotResponse>(spot));
        }

        // Guard: a booking may only free a spot it holds. No recorded holder (a row reserved before the
        // holder column existed) or an empty booking id (admin or repair use) skips the guard.
        if (caller.HasValue && spot.ReservedByBookingId.HasValue && spot.ReservedByBookingId != caller)
        {
            _logger.LogWarning(
                "Release of spot {SpotId} by booking {BookingId} refused: the spot is held by booking {HolderBookingId}.",
                spotId, caller, spot.ReservedByBookingId);
            return new SpotReleaseResult(SpotReleaseOutcome.NotHeld, _mapper.Map<SpotResponse>(spot));
        }

        var before = Snapshot(spot);

        spot.Release();

        // A concurrent release loses here with a concurrency conflict (xmin).
        await _repo.UpdateAsync(spot, ct);

        using var postCommit = StartPostCommitWork();
        var pct = postCommit.Token;

        await InvalidateCountCacheAsync(spot.LotId);

        var log = SpotAuditLog.Create(actorId, "RELEASE_SPOT", spotId, before, Snapshot(spot), ipAddress);
        await _audit.AddAsync(log, pct);

        await _events.PublishAsync(
            new SpotReleasedEvent(spot.SpotId, spot.LotId, actorId, DateTime.UtcNow), pct);

        await TrySyncLotCountsAsync(spot.LotId);

        return new SpotReleaseResult(SpotReleaseOutcome.Released, _mapper.Map<SpotResponse>(spot));
    }

    // ── Lot counts ─────────────────────────────────────────────────────────────

    private const int MaxCountSyncs = 5;

    /// <summary>
    /// Counts the lot's spots and sends the result to the lot. Two changes at the same moment can arrive there
    /// in the wrong order, so the count is repeated after sending and sent again when it is different by then.
    /// </summary>
    public async Task SyncLotCountsAsync(Guid lotId, CancellationToken ct = default)
    {
        var counts = await _repo.GetCountsAsync(lotId, ct);
        for (var i = 0; i < MaxCountSyncs; i++)
        {
            await _lotClient.SetSpotCountsAsync(lotId, counts.Total, counts.Available, ct);

            var now = await _repo.GetCountsAsync(lotId, ct);
            if (now == counts)
                return;
            counts = now;
        }
    }

    /// <summary>Never fails the caller, whose change is already saved. The background sync repairs a missed update.</summary>
    private async Task TrySyncLotCountsAsync(Guid lotId)
    {
        using var postCommit = StartPostCommitWork();
        try
        {
            await SyncLotCountsAsync(lotId, postCommit.Token);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not send the spot counts of lot {LotId}; the background sync will.", lotId);
        }
    }

    // ── Private helpers ────────────────────────────────────────────────────────

    private static readonly TimeSpan PostCommitTimeout = TimeSpan.FromSeconds(15);

    /// <summary>A fresh token (not the request's) for work that must finish once a status change is committed.</summary>
    private static CancellationTokenSource StartPostCommitWork() => new(PostCommitTimeout);

    /// <summary>Guid.Empty (an unset proto field) means "no booking id".</summary>
    private static Guid? NormalizeBookingId(Guid? bookingId)
        => bookingId.HasValue && bookingId.Value != Guid.Empty ? bookingId : null;

    private async Task<ParkingSpot> GetOrThrowAsync(Guid spotId, CancellationToken ct)
        => await _repo.GetByIdAsync(spotId, ct)
           ?? throw new KeyNotFoundException($"Spot '{spotId}' not found.");

    private static void EnsureOwnership(ParkingSpot spot, Guid requesterId)
    {
        if (spot.ManagerId != requesterId)
            throw new NotOwnerException(NotLotOwnerMessage);
    }

    private const string NotLotOwnerMessage = "You do not own this parking spot's lot.";

    /// <summary>
    /// Validates that the lot exists, belongs to the requester and is approved.
    /// Returns the LotDto — caller stores ManagerId on the spot (denormalized).
    /// One HTTP call solves both: IsApproved check + ManagerId retrieval.
    /// </summary>
    private async Task<LotDto> ValidateLotAsync(Guid lotId, Guid requesterId, CancellationToken ct)
    {
        var lot = await _lotClient.GetLotAsync(lotId, ct)
                  ?? throw new KeyNotFoundException("Lot not found.");

        // Only managers reach the create endpoints, so there is no admin exception here.
        if (lot.ManagerId != requesterId)
            throw new NotOwnerException(NotLotOwnerMessage);

        if (!lot.IsApproved)
            throw new InvalidOperationException("Cannot add spots to a lot that has not been approved.");

        return lot;
    }

    private static string Snapshot(ParkingSpot s)
        => JsonSerializer.Serialize(new
        {
            s.SpotId,
            s.LotId,
            s.Status,
            s.ReservedByBookingId,
            s.ReservedAt,
            s.PricePerHour,
            s.Floor,
            s.SpotType,
            s.VehicleType,
            s.IsEvCharging,
            s.IsHandicapped
        });

    private async Task InvalidateCountCacheAsync(Guid lotId)
    {
        try
        {
            await _cache.RemoveAsync($"spots:count:{lotId}");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis invalidation failed for lot count {LotId}", lotId);
        }
    }
}
