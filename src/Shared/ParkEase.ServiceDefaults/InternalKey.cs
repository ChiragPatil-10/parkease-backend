using System.Security.Cryptography;
using System.Text;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ParkEase.ServiceDefaults;

/// <summary>The key services show each other (InternalApi:ServiceKey).</summary>
public static class InternalKey
{
    public const string ConfigKey = "InternalApi:ServiceKey";
    public const string Header    = "x-internal-key";

    /// <summary>False when no key is configured. Takes equally long for every wrong key, so it cannot be guessed by timing.</summary>
    public static bool Matches(string? expected, string? provided)
        => !string.IsNullOrWhiteSpace(expected) && provided is not null &&
           CryptographicOperations.FixedTimeEquals(
               SHA256.HashData(Encoding.UTF8.GetBytes(expected)),
               SHA256.HashData(Encoding.UTF8.GetBytes(provided)));
}

/// <summary>Server side: rejects every gRPC call without the internal key, before any service method runs.</summary>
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
        TRequest request, ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
    {
        if (!InternalKey.Matches(_config[InternalKey.ConfigKey], context.RequestHeaders.GetValue(InternalKey.Header)))
        {
            _logger.LogWarning("Rejected gRPC call to {Method}: missing or invalid internal key.", context.Method);
            throw new RpcException(new Status(StatusCode.Unauthenticated, "Invalid internal service key."));
        }

        return await continuation(request, context);
    }
}

/// <summary>
/// Client side: adds the internal key, and a deadline to every call that does not set its own, so that no call can
/// wait forever. The default is 5 seconds (InternalApi:DeadlineSeconds); the calls are single lookups.
/// </summary>
public sealed class InternalKeyClientInterceptor : Interceptor
{
    private readonly string   _internalKey;
    private readonly TimeSpan _deadline;

    public InternalKeyClientInterceptor(IConfiguration config)
    {
        _internalKey = config[InternalKey.ConfigKey]
            ?? throw new InvalidOperationException("InternalApi:ServiceKey is missing.");
        _deadline = TimeSpan.FromSeconds(config.GetValue("InternalApi:DeadlineSeconds", 5));
    }

    public override TResponse BlockingUnaryCall<TRequest, TResponse>(
        TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context,
        BlockingUnaryCallContinuation<TRequest, TResponse> continuation)
        => continuation(request, Prepare(context));

    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
        TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context,
        AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
        => continuation(request, Prepare(context));

    private ClientInterceptorContext<TRequest, TResponse> Prepare<TRequest, TResponse>(
        ClientInterceptorContext<TRequest, TResponse> context)
        where TRequest : class
        where TResponse : class
    {
        var headers = context.Options.Headers ?? new Metadata();
        headers.Add(InternalKey.Header, _internalKey);

        var options = context.Options.WithHeaders(headers);
        if (options.Deadline is null)
            options = options.WithDeadline(DateTime.UtcNow.Add(_deadline));

        return new ClientInterceptorContext<TRequest, TResponse>(context.Method, context.Host, options);
    }
}
