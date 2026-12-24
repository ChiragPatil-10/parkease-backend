using ParkEase.Payment.Domain.Entities;

namespace ParkEase.Payment.Application.Interfaces;

public interface IPaymentRepository
{
    Task<PaymentEntity?> GetByIdAsync(Guid paymentId, CancellationToken ct = default);

    Task<PaymentEntity?> GetByBookingIdAsync(Guid bookingId, CancellationToken ct = default);

    Task<PaymentEntity?> GetByGatewayOrderIdAsync(string gatewayOrderId, CancellationToken ct = default);

    Task AddAsync(PaymentEntity payment, CancellationToken ct = default);

    Task UpdateAsync(PaymentEntity payment, CancellationToken ct = default);
}
