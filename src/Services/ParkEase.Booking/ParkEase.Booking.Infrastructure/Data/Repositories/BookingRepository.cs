using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Exceptions;
using ParkEase.Booking.Domain.Interfaces;

namespace ParkEase.Booking.Infrastructure.Data.Repositories;

public sealed class BookingRepository : IBookingRepository
{
    private readonly BookingDbContext _db;

    public BookingRepository(BookingDbContext db) => _db = db;

    public Task<BookingEntity?> GetByIdAsync(Guid bookingId, CancellationToken ct = default)
        => _db.Bookings.FirstOrDefaultAsync(b => b.BookingId == bookingId, ct);

    public async Task<IEnumerable<BookingEntity>> GetByDriverIdAsync(Guid driverId, CancellationToken ct = default)
        => await _db.Bookings
                    .Where(b => b.DriverId == driverId)
                    .OrderByDescending(b => b.CreatedAt)
                    .ToListAsync(ct);

    public async Task<IEnumerable<BookingEntity>> GetByLotIdAsync(Guid lotId, CancellationToken ct = default)
        => await _db.Bookings
                    .Where(b => b.LotId == lotId)
                    .OrderByDescending(b => b.CreatedAt)
                    .ToListAsync(ct);

    public async Task<IReadOnlyList<BookingEntity>> GetByLotPagedAsync(
        Guid lotId, BookingStatus? status, int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.Bookings
                       .AsNoTracking()
                       .Where(b => b.LotId == lotId && b.Status != BookingStatus.Pending);

        if (status is not null)
            query = query.Where(b => b.Status == status.Value);

        return await query
                     .OrderByDescending(b => b.CreatedAt)
                     .ThenBy(b => b.BookingId)
                     .Skip((page - 1) * pageSize)
                     .Take(pageSize)
                     .ToListAsync(ct);
    }

    public Task<int> CountActiveByVehicleIdAsync(Guid vehicleId, CancellationToken ct = default)
        => Active.CountAsync(b => b.VehicleId == vehicleId, ct);

    public Task<int> CountActiveByLotIdAsync(Guid lotId, CancellationToken ct = default)
        => Active.CountAsync(b => b.LotId == lotId, ct);

    private IQueryable<BookingEntity> Active => _db.Bookings.Where(
        b => b.Status == BookingStatus.Pending ||
             b.Status == BookingStatus.Confirmed ||
             b.Status == BookingStatus.CheckedIn);

    public Task<BookingEntity?> GetByIdempotencyKeyAsync(
        Guid driverId, string idempotencyKey, CancellationToken ct = default)
        => _db.Bookings.FirstOrDefaultAsync(b => b.DriverId == driverId && b.IdempotencyKey == idempotencyKey, ct);

    public async Task<IReadOnlyList<BookingEntity>> GetPendingCreatedBeforeAsync(
        DateTime cutoffUtc, int take, CancellationToken ct = default)
        => await _db.Bookings
                    .AsNoTracking()
                    .Where(b => b.Status == BookingStatus.Pending && b.CreatedAt < cutoffUtc)
                    .OrderBy(b => b.CreatedAt)
                    .Take(take)
                    .ToListAsync(ct);

    public async Task<IReadOnlyList<BookingEntity>> GetMissedAsync(
        DateTime nowUtc, DateTime unknownEndCutoffUtc, int take, CancellationToken ct = default)
        => await _db.Bookings
                    .AsNoTracking()
                    .Where(b => b.Status == BookingStatus.Confirmed &&
                                (b.PaidUntil != null ? b.PaidUntil <= nowUtc : b.StartTime <= unknownEndCutoffUtc))
                    .OrderBy(b => b.StartTime)
                    .Take(take)
                    .ToListAsync(ct);

    public async Task AddAsync(BookingEntity booking, CancellationToken ct = default)
    {
        // One active booking per vehicle. The lock makes a second request for the same vehicle wait until this
        // one is committed, so both cannot pass the check. PostgreSQL drops it when the transaction ends.
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({booking.VehicleId.ToString()}, 0))", ct);

        if (await CountActiveByVehicleIdAsync(booking.VehicleId, ct) > 0)
            throw new VehicleAlreadyBookedException();

        await _db.Bookings.AddAsync(booking, ct);
        try
        {
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_bookings_idempotency_key"
        })
        {
            _db.Entry(booking).State = EntityState.Detached; // so a later save does not try it again
            throw new DuplicateIdempotencyKeyException(ex);
        }
    }

    public async Task UpdateAsync(BookingEntity booking, CancellationToken ct = default)
    {
        _db.Bookings.Update(booking);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Middleware maps this to HTTP 409
            throw;
        }
    }
}
