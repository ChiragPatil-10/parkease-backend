using Grpc.Core;
using Grpc.Core.Interceptors;

namespace ParkEase.Spot.API.Grpc;

/// <summary>
/// gRPC equivalent of SpotController.ValidateInternalKey — validates the
/// X-Internal-Key metadata entry on every unary call to SpotGrpcService.
///
/// This is the SAME shared-key value/config as the REST version
/// (InternalApi:ServiceKey) for this migration pass — this is intentionally
/// NOT mTLS yet. mTLS is a separate follow-up phase once all six
/// caller/callee pairs are converted (see GRPC_MIGRATION.md once that phase
/// starts).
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
        var provided = context.RequestHeaders.GetValue("x-internal-key"); // gRPC metadata keys are lower-cased on the wire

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
