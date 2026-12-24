using Grpc.Core;
using Microsoft.Extensions.DependencyInjection;
using ParkEase.Booking.Grpc;
using ParkEase.Payment.Application.Interfaces;

namespace ParkEase.Payment.Infrastructure.GrpcClients;

/// <summary>
/// Asks Booking over gRPC. The client is created on first use, so a missing internal key only affects managers
/// who look at a payment, never a driver who pays.
/// </summary>
public sealed class BookingManagerLookup : IBookingManagerLookup
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(5);

    private readonly IServiceProvider _services;

    public BookingManagerLookup(IServiceProvider services) => _services = services;

    public async Task<Guid?> GetManagerIdAsync(Guid bookingId, CancellationToken ct = default)
    {
        var grpc = _services.GetRequiredService<ActiveBookingsService.ActiveBookingsServiceClient>();
        try
        {
            var response = await grpc.GetBookingManagerAsync(
                new GetBookingManagerRequest { BookingId = bookingId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: ct);
            return Guid.Parse(response.ManagerId);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return null;
        }
    }
}
