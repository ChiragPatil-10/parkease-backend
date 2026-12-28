using ParkEase.Payment.Application.Interfaces;
using ParkEase.Payment.Application.Options;
using ParkEase.Payment.Application.Security;
using ParkEase.Payment.Domain.Entities;

namespace ParkEase.Payment.Tests;

internal static class Secrets
{
    // Test-only values; they are not used anywhere else.
    public const string KeyId         = "rzp_test_unittestkey";
    public const string KeySecret     = "unit-test-key-secret";
    public const string WebhookSecret = "unit-test-webhook-secret";

    public static RazorpayOptions Options(string webhookSecret = WebhookSecret) => new()
    {
        KeyId = KeyId, KeySecret = KeySecret, WebhookSecret = webhookSecret
    };

    public static string CheckoutSignature(string orderId, string paymentId) =>
        RazorpaySignature.ComputeHex(KeySecret, $"{orderId}|{paymentId}");
}

internal sealed class FakePaymentRepository : IPaymentRepository
{
    private readonly List<PaymentEntity> _rows = new();

    public int Updates { get; private set; }

    public void Seed(PaymentEntity payment) => _rows.Add(payment);

    public Task<PaymentEntity?> GetByIdAsync(Guid paymentId, CancellationToken ct = default) =>
        Task.FromResult(_rows.FirstOrDefault(p => p.PaymentId == paymentId));

    public Task<PaymentEntity?> GetByBookingIdAsync(Guid bookingId, CancellationToken ct = default) =>
        Task.FromResult(_rows.FirstOrDefault(p => p.BookingId == bookingId));

    public Task<PaymentEntity?> GetByGatewayOrderIdAsync(string gatewayOrderId, CancellationToken ct = default) =>
        Task.FromResult(_rows.FirstOrDefault(p => p.GatewayOrderId == gatewayOrderId));

    public Task AddAsync(PaymentEntity payment, CancellationToken ct = default)
    {
        _rows.Add(payment);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(PaymentEntity payment, CancellationToken ct = default)
    {
        Updates++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeGateway : IPaymentGatewayClient
{
    public string          OrderId        { get; set; } = "order_test";
    public GatewayPayment? PaymentToReturn { get; set; }
    public Exception?      FetchFailure   { get; set; }
    public Exception?      RefundFailure  { get; set; }
    public Exception?      OrderFailure   { get; set; }

    /// <summary>OrderFailure applies to this many calls only.</summary>
    public int  OrderFailures { get; set; } = int.MaxValue;
    public int  OrderCalls    { get; private set; }

    public int FetchCalls  { get; private set; }
    public int RefundCalls { get; private set; }
    public List<(string PaymentId, long Paise)> Refunds { get; } = new();

    public Task<string> CreateOrderAsync(Guid bookingId, decimal amount, CancellationToken ct = default) =>
        ++OrderCalls > OrderFailures || OrderFailure is null ? Task.FromResult(OrderId) : Task.FromException<string>(OrderFailure);

    public Task<GatewayPayment> GetPaymentAsync(string razorpayPaymentId, CancellationToken ct = default)
    {
        FetchCalls++;
        if (FetchFailure is not null) return Task.FromException<GatewayPayment>(FetchFailure);
        return Task.FromResult(PaymentToReturn
            ?? throw new InvalidOperationException("FakeGateway.PaymentToReturn was not set."));
    }

    public Task<string> RefundPaymentAsync(
        string razorpayPaymentId, long amountInPaise, Guid bookingId, CancellationToken ct = default)
    {
        RefundCalls++;
        Refunds.Add((razorpayPaymentId, amountInPaise));
        return RefundFailure is null ? Task.FromResult("rfnd_test") : Task.FromException<string>(RefundFailure);
    }

    /// <summary>The answer to each look for a refund: an id, null (none) or an exception. Empty means none.</summary>
    public Queue<object?> FoundRefunds { get; } = new();
    public Action?        OnLookup     { get; set; }
    public int            LookupCalls  { get; private set; }

    public Task<string?> FindRefundAsync(string razorpayPaymentId, long amountInPaise, CancellationToken ct = default)
    {
        LookupCalls++;
        OnLookup?.Invoke();
        return (FoundRefunds.Count > 0 ? FoundRefunds.Dequeue() : null) switch
        {
            Exception ex => Task.FromException<string?>(ex),
            var id       => Task.FromResult((string?)id)
        };
    }
}

internal sealed class FakeManagers : IBookingManagerLookup
{
    public Guid?      ManagerId { get; set; }
    public Exception? Failure   { get; set; }

    public Task<Guid?> GetManagerIdAsync(Guid bookingId, CancellationToken ct = default) =>
        Failure is null ? Task.FromResult(ManagerId) : Task.FromException<Guid?>(Failure);
}

internal sealed class RecordingPublisher : IEventPublisher
{
    public List<object> Messages { get; } = new();

    public Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class
    {
        Messages.Add(message);
        return Task.CompletedTask;
    }

    public int Count<T>() => Messages.OfType<T>().Count();
}
