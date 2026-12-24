using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ParkEase.Payment.API.Extensions;

namespace ParkEase.Payment.Tests;

/// <summary>Bearer tokens, Authorization headers and claims must never be written to the console.</summary>
[TestFixture]
public class JwtLoggingTests
{
    private const string FakeToken = "eyJhbGciOiJIUzI1NiJ9.fake-payload.fake-signature";

    [Test]
    public async Task BearerEvents_DoNotWriteTheTokenOrHeaderToTheConsole()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Secret"]   = new string('k', 48),
            ["Jwt:Issuer"]   = "ParkEase.Auth",
            ["Jwt:Audience"] = "ParkEase",
            ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=x;Username=u;Password=p",
            ["ConnectionStrings:Redis"] = "localhost:6379",
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPaymentServices(config);
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);

        // Null means "no custom handlers" (the framework then uses its silent defaults).
        var events = options.Events ?? new JwtBearerEvents();

        var http = new DefaultHttpContext();
        http.Request.Headers.Authorization = "Bearer " + FakeToken;
        var scheme = new AuthenticationScheme(
            JwtBearerDefaults.AuthenticationScheme, null, typeof(JwtBearerHandler));

        var original = Console.Out;
        var captured = new StringWriter();
        Console.SetOut(captured);
        try
        {
            await events.MessageReceived(new MessageReceivedContext(http, scheme, options));
            await events.AuthenticationFailed(
                new AuthenticationFailedContext(http, scheme, options) { Exception = new Exception("boom " + FakeToken) });
        }
        finally
        {
            Console.SetOut(original);
        }

        Assert.That(captured.ToString(), Does.Not.Contain(FakeToken).And.Not.Contain("Bearer"));
    }
}
