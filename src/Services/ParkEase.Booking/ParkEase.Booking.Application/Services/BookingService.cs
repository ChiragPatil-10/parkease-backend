using AutoMapper;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Exceptions;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Application.Validators;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Exceptions;
using ParkEase.Booking.Domain.Interfaces;

namespace ParkEase.Booking.Application.Services;

public sealed class BookingService : IBookingService
{
    // Separate key namespace from the saga consumers' message-level idempotency
    // ("idempotency:{MessageId}") — this one guards the REST endpoint against
    // double-submit; that one guards at-least-once redelivery of saga events.
    // The two must never share a namespace.
    private const string HttpIdempotencyPrefix = "idempotency:http:";
    private static readonly TimeSpan IdempotencyTtl = TimeSpan.FromHours(24);

    private readonly IBookingRepository      _repo;
    private readonly ISpotServiceClient       _spotClient;
    private readonly IVehicleServiceClient    _vehicleClient;
    private readonly ILotServiceClient        _lotClient;
    private readonly ISagaTrigger             _sagaTrigger;
    private readonly IDistributedCache        _cache;
    private readonly IMapper                  _mapper;
    private readonly ILogger<BookingService>  _logger;
    private readonly BookingCreationValidator _creationValidator;
    private readonly BookingRulesOptions      _rules;

    public BookingService(
        IBookingRepository       repo,
        ISpotServiceClient       spotClient,
        IVehicleServiceClient    vehicleClient,
        ILotServiceClient        lotClient,
        ISagaTrigger             sagaTrigger,
        IDistributedCache        cache,
        IMapper                  mapper,
        ILogger<BookingService>  logger,
        BookingCreationValidator creationValidator,
        BookingRulesOptions      rules)
    {
        _creationValidator = creationValidator;
        _rules         = rules;
        _repo          = repo;
        _spotClient    = spotClient;
        _vehicleClient = vehicleClient;
        _lotClient     = lotClient;
        _sagaTrigger   = sagaTrigger;
        _cache         = cache;
        _mapper        = mapper;
        _logger        = logger;
    }

    // ── Create ─────────────────────────────────────────────────────────────────

    public async Task<(BookingResponse Booking, bool WasReplay)> CreateAsync(
        Guid driverId, CreateBookingRequest req, CancellationToken ct = default)
    {
        // Scoped to the driver: a key only ever replays the caller's own booking.
        var key      = req.IdempotencyKey.Trim();
        var cacheKey = $"{HttpIdempotencyPrefix}{driverId}:{key}";

        // Fast path: this exact idempotency key was already used — return the
        // existing booking instead of creating a duplicate.
        var existing = await _repo.GetByIdempotencyKeyAsync(driverId, key, ct);
        if (existing is not null)
        {
            _logger.LogInformation(
                "Idempotent replay for key {IdempotencyKey} — returning existing booking {BookingId}",
                req.IdempotencyKey, existing.BookingId);
            return (ToResponse(existing), true);
        }

        var cached = await _cache.GetStringAsync(cacheKey, ct);
        if (cached is not null)
        {
            // The first request may have finished between the lookup above and this one.
            existing = await _repo.GetByIdempotencyKeyAsync(driverId, key, ct);
            if (existing is not null)
                return (ToResponse(existing), true);

            throw new InvalidOperationException(
                "A booking request with this idempotency key is already being processed.");
        }

        // Validate the vehicle exists, is active, and belongs to this driver.
        var vehicle = await _vehicleClient.ValidateAsync(req.VehicleId, ct)
            ?? throw new KeyNotFoundException($"Vehicle '{req.VehicleId}' not found.");

        if (!vehicle.IsActive)
            throw new InvalidOperationException("This vehicle is not active.");
        if (vehicle.DriverId != driverId)
            throw new NotOwnerException("You do not own this vehicle.");
        if (!Enum.TryParse<VehicleType>(vehicle.VehicleType, out var vehicleType))
            throw new InvalidOperationException($"Unrecognized vehicle type '{vehicle.VehicleType}'.");

        // Spot Service only checks a spot's own SpotType against its own VehicleType; nothing
        // there compares the booking's vehicle with the spot. Both checks below belong to
        // Booking Service: EV-only spots, and the spot's vehicle type vs the driver's vehicle.
        var spot = await _spotClient.GetSpotAsync(req.SpotId, ct)
            ?? throw new KeyNotFoundException($"Spot '{req.SpotId}' not found.");
        if (spot.IsEvCharging && !vehicle.IsElectric)
            throw new InvalidOperationException("This spot is reserved for electric vehicles only.");

        if (!Enum.TryParse<VehicleType>(spot.VehicleType, out var spotVehicleType))
            throw new InvalidOperationException($"Unrecognized spot vehicle type '{spot.VehicleType}'.");
        if (spotVehicleType != vehicleType)
            throw new InvalidOperationException(
                $"This spot is for {VehicleTypeWords(spotVehicleType)} vehicles. Choose a spot that matches your vehicle.");

        // Input rules (lot, start time, amount) and the spot-availability fast fail.
        // Runs only after the idempotent-replay lookup above, and BEFORE the
        // idempotency key is reserved below so a rejected request doesn't burn
        // its key. The saga's reserve step remains the final authority on availability.
        _creationValidator.Validate(req, spot);

        // Also before the key is reserved: the lot must exist, be approved and be open.
        var lot = await GetBookableLotAsync(req.LotId, ct);

        // Reserve the idempotency key BEFORE creating the booking, so a concurrent
        // duplicate submit hits the "already being processed" branch above.
        await _cache.SetStringAsync(
            cacheKey, "1",
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = IdempotencyTtl },
            ct);

        var booking = BookingEntity.Create(
            driverId,
            req.LotId,
            req.SpotId,
            req.VehicleId,
            vehicleType,
            req.StartTime,
            req.TotalAmount,
            req.IdempotencyKey,
            NullIfEmpty(lot.Name),
            NullIfEmpty(spot.SpotNumber),
            NullIfEmpty(spot.SpotType),
            NullIfEmpty(vehicle.PlateNumber),
            // The validator made sure the amount is the hourly price times a whole number of hours.
            (int)(req.TotalAmount / spot.PricePerHour));

        try
        {
            // Hands the booking to the saga, which drives SpotReserving → PaymentPending → Confirmed. The command
            // is stored with the booking by AddAsync: either both exist or neither.
            await _sagaTrigger.SendAsync(
                new CreateBookingCommand(
                    booking.BookingId,
                    booking.DriverId,
                    booking.LotId,
                    booking.SpotId,
                    booking.VehicleId,
                    booking.VehicleType,
                    booking.StartTime,
                    booking.TotalAmount),
                ct);

            await _repo.AddAsync(booking, ct);
        }
        catch (DuplicateIdempotencyKeyException)
        {
            // Another request with this key won the race; its booking is the answer. Only the winner starts the saga.
            var winner = await _repo.GetByIdempotencyKeyAsync(driverId, key, ct);
            if (winner is not null)
                return (ToResponse(winner), true);

            // The key belongs to another driver. Say nothing about that booking.
            throw new InvalidOperationException("This idempotency key cannot be used. Send a new key for each booking.");
        }
        catch (VehicleAlreadyBookedException ex)
        {
            // A second copy of this same request may have stored the booking a moment ago: that is a replay.
            var winner = await _repo.GetByIdempotencyKeyAsync(driverId, key, ct);
            if (winner is not null)
                return (ToResponse(winner), true);

            await TryReleaseKeyAsync(cacheKey);
            throw new InvalidOperationException(ex.Message, ex); // 409
        }
        catch
        {
            // Nothing was stored, so a retry with the same key must not be blocked until the marker expires.
            await TryReleaseKeyAsync(cacheKey);
            throw;
        }

        _logger.LogInformation(
            "Booking {BookingId} created (Pending) for driver {DriverId}, spot {SpotId}",
            booking.BookingId, driverId, req.SpotId);

        return (ToResponse(booking), false);
    }

    // ── Read ───────────────────────────────────────────────────────────────────

    public async Task<BookingResponse> GetByIdAsync(Guid bookingId, Guid requesterId, CancellationToken ct = default)
    {
        var booking = await GetOrThrowAsync(bookingId, ct);
        EnsureOwnership(booking, requesterId);
        return ToResponse(booking);
    }

    public async Task<IReadOnlyList<BookingResponse>> GetByDriverAsync(
        Guid driverId, string? status, int page, int pageSize, CancellationToken ct = default)
    {
        var filter = ParseStatus(status, Enum.GetValues<BookingStatus>());
        (page, pageSize) = Clamp(page, pageSize);

        var bookings = await _repo.GetByDriverPagedAsync(driverId, filter, page, pageSize, ct);
        return bookings.Select(ToResponse).ToList();
    }

    /// <summary>Null for "all". Unknown values are rejected without echoing them.</summary>
    private static BookingStatus? ParseStatus(string? status, IEnumerable<BookingStatus> allowed)
    {
        if (string.IsNullOrWhiteSpace(status))
            return null;

        foreach (var s in allowed)
            if (string.Equals(s.ToString(), status.Trim(), StringComparison.OrdinalIgnoreCase))
                return s;
        throw new ArgumentException("Unknown status filter.");
    }

    private static (int Page, int PageSize) Clamp(int page, int pageSize)
        => (Math.Clamp(page, 1, MaxPage), Math.Clamp(pageSize, 1, MaxLotPageSize));

    private const int MaxPage = 100_000; // keeps (page - 1) * pageSize inside an int

    public const int MaxLotPageSize = 50;

    private static readonly BookingStatus[] ManagerVisibleStatuses =
    {
        BookingStatus.Confirmed, BookingStatus.CheckedIn, BookingStatus.Completed,
        BookingStatus.Cancelled, BookingStatus.NoShow
    };

    public async Task<IReadOnlyList<ManagerLotBookingResponse>> GetByLotAsync(
        Guid lotId, Guid managerId, string? status, int page, int pageSize, CancellationToken ct = default)
    {
        // Pending (unpaid holds) is never visible to managers; unknown values are rejected without echoing them.
        var statusFilter = ParseStatus(status, ManagerVisibleStatuses);

        // Fail closed: a lookup error other than "not found" propagates and nothing is queried.
        // A missing lot and someone else's lot are indistinguishable.
        var lot = await _lotClient.GetLotAsync(lotId, ct);
        if (lot is null || lot.ManagerId != managerId)
            throw new KeyNotFoundException($"Lot '{lotId}' not found.");

        (page, pageSize) = Clamp(page, pageSize);

        var bookings = await _repo.GetByLotPagedAsync(lotId, statusFilter, page, pageSize, ct);
        return bookings.Select(b => _mapper.Map<ManagerLotBookingResponse>(b)).ToList();
    }

    // ── Check-in (synchronous, outside the saga) ────────────────────────────────

    public async Task<BookingResponse> CheckInAsync(Guid bookingId, Guid driverId, CancellationToken ct = default)
    {
        var booking = await GetOrThrowAsync(bookingId, ct);
        EnsureOwnership(booking, driverId);

        // Before the Spot call: a booking that cannot be checked in must never change the spot.
        booking.EnsureCanCheckIn();

        // Synchronous call — if Spot Service rejects this, the exception propagates
        // straight back to the caller (the driver is standing at the gate; this is
        // not a fire-and-forget workflow step like the saga's other transitions).
        await _spotClient.OccupyAsync(booking.SpotId, driverId, booking.BookingId, ct);

        booking.CheckIn();
        await _repo.UpdateAsync(booking, ct);

        _logger.LogInformation("Booking {BookingId} checked in for driver {DriverId}", bookingId, driverId);

        return ToResponse(booking);
    }

    // ── Check-out (saga completion path) ────────────────────────────────────────

    public async Task<BookingResponse> CheckOutAsync(Guid bookingId, Guid driverId, CancellationToken ct = default)
    {
        var booking = await GetOrThrowAsync(bookingId, ct);
        EnsureOwnership(booking, driverId);

        if (booking.Status != BookingStatus.CheckedIn)
            throw new InvalidOperationException(
                $"Cannot check out a booking in status '{booking.Status}' — must be CheckedIn.");

        await _sagaTrigger.SendAsync(new CheckOutBookingCommand(booking.BookingId, booking.TotalAmount), ct);

        _logger.LogInformation("Booking {BookingId} checkout triggered for driver {DriverId}", bookingId, driverId);

        // The saga drives Completing → Completed asynchronously; return current
        // (still CheckedIn) state — caller can poll GetById for the final status.
        return ToResponse(booking);
    }

    // ── Cancel (saga cancellation/compensation path) ────────────────────────────

    public async Task<BookingResponse> CancelAsync(
        Guid bookingId, Guid driverId, string? reason, CancellationToken ct = default)
    {
        var booking = await GetOrThrowAsync(bookingId, ct);
        EnsureOwnership(booking, driverId);

        if (booking.Status is BookingStatus.Completed or BookingStatus.Cancelled or BookingStatus.NoShow)
            throw new InvalidOperationException($"Cannot cancel a booking in status '{booking.Status}'.");

        // The booking is prepaid: once the driver has checked in, the stay has started and a
        // cancel would refund time already used. They should check out instead.
        if (booking.Status == BookingStatus.CheckedIn)
            throw new InvalidOperationException("Cannot cancel after check-in.");

        // After the paid hours the booking is a no-show, which is not refunded. Without this check a driver could
        // still get everything back in the moment before the sweeper runs.
        if (booking.Status == BookingStatus.Confirmed && booking.PaidTimeHasEnded(DateTime.UtcNow))
            throw new InvalidOperationException("The paid time for this booking has ended, so it can no longer be cancelled.");

        // The entity requires a text. An empty one would only fail later, in the saga, after the driver got a 200.
        reason = string.IsNullOrWhiteSpace(reason) ? "Cancelled by the driver." : reason.Trim();

        await _sagaTrigger.SendAsync(new CancelBookingCommand(booking.BookingId, reason, CancellationReason.DriverCancelled), ct);

        _logger.LogInformation("Booking {BookingId} cancellation triggered for driver {DriverId}", bookingId, driverId);

        return ToResponse(booking);
    }

    // ── Internal — called by Vehicle Service ────────────────────────────────────

    public async Task<ActiveBookingsCheck> CheckActiveBookingsAsync(Guid vehicleId, CancellationToken ct = default)
    {
        var count = await _repo.CountActiveByVehicleIdAsync(vehicleId, ct);
        return new ActiveBookingsCheck(HasActiveBookings: count > 0, ActiveBookingCount: count);
    }

    public async Task<Guid?> GetManagerIdAsync(Guid bookingId, CancellationToken ct = default)
    {
        var booking = await _repo.GetByIdAsync(bookingId, ct);
        return booking is null ? null : (await _lotClient.GetLotAsync(booking.LotId, ct))?.ManagerId;
    }

    public async Task<ActiveBookingsCheck> CheckActiveLotBookingsAsync(Guid lotId, CancellationToken ct = default)
    {
        var count = await _repo.CountActiveByLotIdAsync(lotId, ct);
        return new ActiveBookingsCheck(HasActiveBookings: count > 0, ActiveBookingCount: count);
    }

    // ── Private helpers ────────────────────────────────────────────────────────

    /// <summary>Maps the entity and, while it is awaiting payment, adds the time it will be cancelled if unpaid.</summary>
    private BookingResponse ToResponse(BookingEntity booking)
    {
        var response = _mapper.Map<BookingResponse>(booking);

        return booking.Status == BookingStatus.Pending && _rules.PaymentTimeoutMinutes > 0
            ? response with { PaymentDueAt = DateTime.SpecifyKind(booking.CreatedAt, DateTimeKind.Utc)
                                                  .AddMinutes(_rules.PaymentTimeoutMinutes) }
            : response;
    }

    private async Task TryReleaseKeyAsync(string cacheKey)
    {
        try
        {
            await _cache.RemoveAsync(cacheKey, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not release the idempotency key after a failed booking.");
        }
    }

    public const string LotUnknownMessage =
        "We couldn't check this parking lot right now. Nothing was booked or charged. Please try again in a moment.";

    private static string? NullIfEmpty(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value;

    private static string VehicleTypeWords(VehicleType t) => t switch
    {
        VehicleType.TwoWheeler  => "Two Wheeler",
        VehicleType.FourWheeler => "Four Wheeler",
        VehicleType.Heavy       => "Heavy",
        _                       => t.ToString()
    };

    /// <summary>
    /// The lot, once it is known to accept bookings. A deleted lot is a 404, a closed or unapproved one a 409.
    /// When the lot service cannot be reached the booking is refused (503): the driver can try again in a moment,
    /// but a paid booking for a closed lot is much harder to put right.
    /// </summary>
    private async Task<LotDto> GetBookableLotAsync(Guid lotId, CancellationToken ct)
    {
        LotDto? lot;
        try
        {
            lot = await _lotClient.GetLotAsync(lotId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Could not read lot {LotId}; the booking is refused.", lotId);
            throw new ServiceUnavailableException(LotUnknownMessage, ex);
        }

        if (lot is null)
            throw new KeyNotFoundException("This parking lot no longer exists.");
        if (!lot.IsApproved)
            throw new InvalidOperationException("This parking lot is not available for booking.");
        if (!lot.IsOpen)
            throw new InvalidOperationException("This parking lot is closed.");

        return lot;
    }

    private static KeyNotFoundException NotFound(Guid bookingId)
        => new($"Booking '{bookingId}' not found.");

    private async Task<BookingEntity> GetOrThrowAsync(Guid bookingId, CancellationToken ct)
        => await _repo.GetByIdAsync(bookingId, ct) ?? throw NotFound(bookingId);

    /// <summary>
    /// Another driver's booking is reported exactly like a missing one (same exception, same message → 404),
    /// so a caller can neither tell that the booking exists nor act on it. Always call this before any side effect.
    /// </summary>
    private static void EnsureOwnership(BookingEntity booking, Guid requesterId)
    {
        if (booking.DriverId != requesterId)
            throw NotFound(booking.BookingId);
    }
}
