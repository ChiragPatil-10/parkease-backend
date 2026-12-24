using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.Extensions.Configuration;

namespace ParkEase.Spot.Infrastructure.GrpcClients;

/// <summary>
/// Client-side gRPC interceptor attaching X-Internal-Key as call metadata.
/// Same pattern as Booking's InternalKeyClientInterceptor — see that file's
/// header comment for the full explanation of what this replaces (the old
/// per-client DefaultRequestHeaders approach) and why it's not mTLS yet.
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
