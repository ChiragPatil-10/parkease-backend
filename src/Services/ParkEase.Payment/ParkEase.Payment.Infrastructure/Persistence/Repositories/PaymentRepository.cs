using Microsoft.EntityFrameworkCore;
using ParkEase.Payment.Application.Interfaces;
using ParkEase.Payment.Domain.Entities;

namespace ParkEase.Payment.Infrastructure.Persistence.Repositories;

public sealed class PaymentRepository : IPaymentRepository
{
    private readonly PaymentDbContext _db;

    public PaymentRepository(PaymentDbContext db) => _db = db;

    public Task<PaymentEntity?> GetByIdAsync(Guid paymentId, CancellationToken ct = default)
        => _db.Payments.FirstOrDefaultAsync(p => p.PaymentId == paymentId, ct);

    public Task<PaymentEntity?> GetByBookingIdAsync(Guid bookingId, CancellationToken ct = default)
        => _db.Payments.FirstOrDefaultAsync(p => p.BookingId == bookingId, ct);

    public Task<PaymentEntity?> GetByGatewayOrderIdAsync(string gatewayOrderId, CancellationToken ct = default)
        => _db.Payments.FirstOrDefaultAsync(p => p.GatewayOrderId == gatewayOrderId, ct);

    public async Task AddAsync(PaymentEntity payment, CancellationToken ct = default)
    {
        await _db.Payments.AddAsync(payment, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(PaymentEntity payment, CancellationToken ct = default)
    {
        _db.Payments.Update(payment);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Middleware maps this to HTTP 409 — consistent with Booking's repository.
            throw;
        }
    }
}
