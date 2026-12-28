using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;
using ParkEase.Auth.Infrastructure.Options;
using ParkEase.Auth.Infrastructure.Services;
using ParkEase.Gateway.API.Extensions;

namespace ParkEase.Correctness.Tests;

/// <summary>The Gateway must be able to read the tokens of Auth, or everyone behind one address shares one limit.</summary>
[TestFixture]
public class GatewayTokenTests
{
    private const string Secret = "placeholder-not-a-real-secret-placeholder-1234567890";

    /// <summary>
    /// This test project gets newer packages from other projects, so it cannot show a mismatch by running.
    /// The list of the Gateway's own packages can.
    /// </summary>
    [TestCase("ParkEase.Gateway.API")]
    [TestCase("ParkEase.Auth.API")]
    public void TokenPackages_AreOneVersion(string service)
    {
        var file = Path.Combine(AppContext.BaseDirectory, service + ".deps.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var packages = doc.RootElement.GetProperty("libraries").EnumerateObject()
            .Select(p => p.Name.Split('/'))
            .Where(p => p[0].StartsWith("Microsoft.IdentityModel.") || p[0] == "System.IdentityModel.Tokens.Jwt")
            .ToList();

        Assert.That(packages.Select(p => p[0]), Does.Contain("Microsoft.IdentityModel.JsonWebTokens"));
        Assert.That(packages.Select(p => p[1]).Distinct().Count(), Is.EqualTo(1),
            string.Join(", ", packages.Select(p => string.Join(' ', p))));
    }

    [Test]
    public async Task TwoSignedInUsers_OnOneAddress_HaveTheirOwnLimit()
    {
        await using var factory = new WebApplicationFactory<SessionOriginCheck>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("Jwt:Secret", Secret);
            b.UseSetting("RateLimiting:DefaultTokenLimit", "1");
            b.UseSetting("RateLimiting:DefaultReplenishSeconds", "3600");
            b.UseSetting("ReverseProxy:Clusters:auth-cluster:HealthCheck:Active:Enabled", "false");
        });
        using var client = factory.CreateClient();
        var tokens = new TokenService(Options.Create(new JwtOptions { Secret = Secret }));

        async Task<bool> Limited(User user)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/profile");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.GenerateAccessToken(user).AccessToken);
            return (await client.SendAsync(request)).StatusCode == HttpStatusCode.TooManyRequests;
        }

        var a = User.Create("A", "a@example.com", "hash", UserRole.Driver);
        var b = User.Create("B", "b@example.com", "hash", UserRole.Driver);

        Assert.That(await Limited(a), Is.False);
        Assert.That(await Limited(a), Is.True, "A has used the allowance");
        Assert.That(await Limited(b), Is.False, "B has an allowance of their own");
    }
}
