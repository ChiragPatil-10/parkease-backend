using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.Extensions.Configuration;

namespace ParkEase.Booking.Infrastructure.GrpcClients;

/// <summary>
/// Client-side gRPC interceptor attaching X-Internal-Key as call metadata.
/// Shared across every internal gRPC client this service registers (Spot,
/// ParkingLot, and — once converted — Vehicle), since all of them use the
/// same InternalApi:ServiceKey check on the server side. Replaces the old
/// per-client "_http.DefaultRequestHeaders.Add(\"X-Internal-Key\", ...)"
/// pattern — gRPC channels have no equivalent of default headers, so this
/// runs per-call instead, via Interceptor.
///
/// Same shared-key value/config as before — this is NOT mTLS, see the note in
/// each service's InternalKeyAuthInterceptor for why that's a separate,
/// later phase.
/// </summary>
public sealed class InternalKeyClientInterceptor : Interceptor
{
    private readonly string _internalKey;

    public InternalKeyClientInterceptor(IConfiguration config)
    {
        _internalKey = config["InternalApi:ServiceKey"]
            ?? throw new InvalidOperationException("InternalApi:ServiceKey is missing.");
    }

    public override TResponse BlockingUnaryCall<TRequest, TResponse>(
        TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context,
        BlockingUnaryCallContinuation<TRequest, TResponse> continuation)
        => continuation(request, WithAuthHeader(context));

    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
        TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context,
        AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
        => continuation(request, WithAuthHeader(context));

    private ClientInterceptorContext<TRequest, TResponse> WithAuthHeader<TRequest, TResponse>(
        ClientInterceptorContext<TRequest, TResponse> context)
        where TRequest : class
        where TResponse : class
    {
        var headers = context.Options.Headers ?? new Metadata();
        headers.Add("x-internal-key", _internalKey);

        var options = context.Options.WithHeaders(headers);
        return new ClientInterceptorContext<TRequest, TResponse>(context.Method, context.Host, options);
    }
}
