using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace ParkEase.ServiceDefaults;

public static class ServiceResilience
{
    /// <summary>
    /// For the services outside ParkEase (Razorpay, Google, Nominatim): a limit per attempt and in total, one or
    /// two repeats of a failed GET, and a pause for everyone while the service is clearly down.
    /// Only GET is repeated. A POST (order, refund, sign-in code) may already have been carried out.
    /// Internal gRPC calls do not use this; they have a deadline (InternalKeyClientInterceptor).
    /// </summary>
    public static IHttpClientBuilder AddExternalServiceResilience(this IHttpClientBuilder client, int retries = 2)
    {
        client.AddStandardResilienceHandler(options =>
        {
            options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(8);
            options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(15);
            options.Retry.MaxRetryAttempts = retries;
            options.Retry.Delay = TimeSpan.FromMilliseconds(500);
            options.Retry.ShouldHandle = args => ValueTask.FromResult(
                args.Context.GetRequestMessage()?.Method == HttpMethod.Get &&
                HttpClientResiliencePredicates.IsTransient(args.Outcome));
            options.CircuitBreaker.MinimumThroughput = 10;
            options.CircuitBreaker.FailureRatio = 0.5;
            options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
            options.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(15);
        });
        return client;
    }
}
