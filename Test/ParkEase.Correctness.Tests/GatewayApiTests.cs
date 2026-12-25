using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using ParkEase.Gateway.API.Extensions;

namespace ParkEase.Correctness.Tests;

/// <summary>The Gateway as it runs, in memory. The services behind it are not there, so a request that passes ends as 502 to 504.</summary>
[TestFixture]
public class GatewayApiTests
{
    private const string Website = "https://parkease.test";
    private WebApplicationFactory<SessionOriginCheck> _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void SetUp()
    {
        _factory = new WebApplicationFactory<SessionOriginCheck>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("Jwt:Secret", "placeholder-not-a-real-secret-placeholder-1234567890");
            b.UseSetting("Cors:AllowedOrigins:0", Website);
            b.UseSetting("RateLimiting:AuthLoginPermitLimit", "2");
            foreach (var cluster in new[] { "auth", "parkinglot" })
                b.UseSetting($"ReverseProxy:Clusters:{cluster}-cluster:HealthCheck:Active:Enabled", "false");
        });
        _client = _factory.CreateClient();
    }

    [OneTimeTearDown]
    public void TearDown()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private async Task<HttpResponseMessage> Post(string path, string? origin)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (origin is not null) request.Headers.Add("Origin", origin);
        return await _client.SendAsync(request);
    }

    [TestCase("/api/v1/auth/refresh")]
    [TestCase("/api/v1/auth/logout")]
    public async Task AnotherWebsite_CannotUseTheSessionCookie(string path)
    {
        Assert.That((await Post(path, "https://evil.test")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((int)(await Post(path, Website)).StatusCode, Is.GreaterThanOrEqualTo(502), "passed on to Auth");
        Assert.That((int)(await Post(path, null)).StatusCode, Is.GreaterThanOrEqualTo(502));
    }

    [Test]
    public async Task OnlyOurWebsite_MaySendCredentials()
    {
        async Task<HttpResponseHeaders> Preflight(string origin)
        {
            using var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/auth/refresh");
            request.Headers.Add("Origin", origin);
            request.Headers.Add("Access-Control-Request-Method", "POST");
            return (await _client.SendAsync(request)).Headers;
        }

        Assert.That((await Preflight(Website)).GetValues("Access-Control-Allow-Credentials"), Is.EqualTo(new[] { "true" }));
        Assert.That((await Preflight("https://evil.test")).Contains("Access-Control-Allow-Origin"), Is.False);
    }

    [Test]
    public async Task Login_IsLimited_WithRetryAfter_AndTheUsualEnvelope()
    {
        await Post("/api/v1/auth/login", Website);
        await Post("/api/v1/auth/login", Website);
        var third = await Post("/api/v1/auth/login", Website);

        Assert.That(third.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(third.Headers.RetryAfter, Is.Not.Null);
        Assert.That(await third.Content.ReadAsStringAsync(), Does.Contain("\"success\":false"));
    }

    [TestCase("/health/live")]
    [TestCase("/health/ready")]
    public async Task Health_Answers(string path)
        => Assert.That((await _client.GetAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.OK));

    private static IConfiguration Config(params (string, string)[] values) => new ConfigurationBuilder()
        .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Item1, v.Item2))).Build();

    [Test]
    public void ForwardedHeaders_AreIgnored_UnlessAProxyIsNamed()
    {
        Assert.That(TrustedProxies.Read(Config()), Is.Null);

        var options = TrustedProxies.Read(Config(
            ("ForwardedHeaders:KnownProxies:0", "10.1.2.3"), ("ForwardedHeaders:KnownNetworks:0", "10.0.0.0/8")))!;
        Assert.Multiple(() =>
        {
            Assert.That(options.KnownProxies, Is.EqualTo(new[] { IPAddress.Parse("10.1.2.3") }), "and not localhost");
            Assert.That(options.KnownNetworks.Single().PrefixLength, Is.EqualTo(8));
        });
    }
}
