using Grpc.Core;
using Grpc.Core.Interceptors;

namespace ParkEase.Booking.API.Grpc;

/// <summary>
/// gRPC equivalent of BookingController.ValidateInternalKey — same pattern as
/// every other server converted in this migration (Spot, ParkingLot, Vehicle).
/// This validates INBOUND calls to Booking's own gRPC surface (from Vehicle);
/// it is unrelated to InternalKeyClientInterceptor in Booking.Infrastructure,
/// which attaches the same header on Booking's OUTBOUND calls to Spot,
/// ParkingLot, and Vehicle. Booking now has both roles simultaneously — see
/// booking.proto's header comment.
/// </summary>
public sealed class InternalKeyAuthInterceptor : Interceptor
{
    private readonly IConfiguration _config;
    private readonly ILogger<InternalKeyAuthInterceptor> _logger;

    public InternalKeyAuthInterceptor(IConfiguration config, ILogger<InternalKeyAuthInterceptor> logger)
    {
        _config = config;
        _logger = logger;
    }

    public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request,
        ServerCallContext context,
        UnaryServerMethod<TRequest, TResponse> continuation)
    {
        var expected = _config["InternalApi:ServiceKey"];
        var provided = context.RequestHeaders.GetValue("x-internal-key");

        if (string.IsNullOrWhiteSpace(expected) || provided != expected)
        {
            _logger.LogWarning(
                "Rejected gRPC call to {Method}: missing or invalid x-internal-key metadata.",
                context.Method);

            throw new RpcException(new Status(StatusCode.Unauthenticated, "Invalid internal service key."));
        }

        return await continuation(request, context);
    }
}
