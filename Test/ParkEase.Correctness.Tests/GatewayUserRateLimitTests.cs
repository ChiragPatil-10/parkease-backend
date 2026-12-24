using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ParkEase.Gateway.API.Extensions;

namespace ParkEase.Correctness.Tests;

/// <summary>Signed-in users each get their own allowance, also behind one shared address (BE-006).</summary>
[TestFixture]
public class GatewayUserRateLimitTests
{
    private ServiceProvider _provider = null!;
    private RateLimiterOptions _options = null!;

    [SetUp]
    public void SetUp()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddGatewayServices(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            // Placeholder only so the registration code runs; not a real secret.
            ["Jwt:Secret"] = "placeholder-not-a-real-secret-placeholder-1234567890",
            ["RateLimiting:DefaultTokenLimit"] = "1",
            ["RateLimiting:DefaultReplenishSeconds"] = "3600",
        }).Build());
        _provider = services.BuildServiceProvider();
        _options  = _provider.GetRequiredService<IOptions<RateLimiterOptions>>().Value;
    }

    [TearDown]
    public void TearDown()
    {
        _options.GlobalLimiter!.Dispose();
        _provider.Dispose();
    }

    private bool Allowed(string? userId, string ip = "10.0.0.1", string claim = ClaimTypes.NameIdentifier)
    {
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        if (userId is not null)
            http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(claim, userId)], "test"));
        return _options.GlobalLimiter!.AttemptAcquire(http).IsAcquired;
    }

    [TestCase(ClaimTypes.NameIdentifier)]
    [TestCase("sub")]
    public void TwoUsersOnOneAddress_DoNotShareAnAllowance(string claim)
    {
        Assert.That(Allowed("a", claim: claim), Is.True);
        Assert.That(Allowed("a", claim: claim), Is.False, "the first user has used the allowance");
        Assert.That(Allowed("b", claim: claim), Is.True);
    }

    [Test]
    public void OneUser_CannotGetMoreByChangingAddress()
    {
        Assert.That(Allowed("a", "10.0.0.1"), Is.True);
        Assert.That(Allowed("a", "10.0.0.2"), Is.False);
    }

    [Test]
    public void AnonymousCalls_AreStillLimitedPerAddress()
    {
        Assert.That(Allowed(null, "10.0.0.1"), Is.True);
        Assert.That(Allowed(null, "10.0.0.1"), Is.False);
        Assert.That(Allowed(null, "10.0.0.2"), Is.True);
    }
}
