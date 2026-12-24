using Grpc.Core;
using Grpc.Core.Interceptors;

namespace ParkEase.Vehicle.API.Grpc;

/// <summary>
/// gRPC equivalent of VehicleController.ValidateInternalKey — same pattern as
/// ParkEase.Spot.API.Grpc.InternalKeyAuthInterceptor (pair 1) and
/// ParkEase.ParkingLot.API.Grpc.InternalKeyAuthInterceptor (pair 2/3). Uses
/// the same shared-key config (InternalApi:ServiceKey) as REST, for this
/// migration pass only — mTLS is a separate later phase.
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
