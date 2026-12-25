using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using ParkEase.Auth.API;

namespace ParkEase.Auth.Tests;

/// <summary>The whole Auth service in memory with a real, throw-away PostgreSQL. RabbitMQ is not needed: events wait in the outbox.</summary>
[TestFixture]
public class AuthApiTests
{
    private const string Password = "Driver@123";

    private static Task Run(Func<HttpClient, Task> test) => TempPostgres.RunAsync(async cs =>
    {
        await using var factory = new WebApplicationFactory<RefreshCookie>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:DefaultConnection", cs);
            b.UseSetting("Database:MigrateOnStartup", "true");
            b.UseSetting("Jwt:Secret", "placeholder-not-a-real-secret-placeholder-1234567890");
            b.UseSetting("InternalApi:ServiceKey", "placeholder");
            b.UseSetting("AdminSeed:Email", "admin@example.test");
            b.UseSetting("AdminSeed:Password", "Admin@12345");
        });
        // https, because the cookie is Secure.
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        await test(client);
    });

    private static async Task<JsonElement> Data(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.IsSuccessStatusCode, Is.True, body);
        return JsonDocument.Parse(body).RootElement.GetProperty("data");
    }

    private static Task<HttpResponseMessage> Get(HttpClient client, string path, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> Register(HttpClient client) => client.PostAsJsonAsync(
        "/api/v1/auth/register/driver",
        new { fullName = "Test Driver", email = "driver@example.test", password = Password, phone = "9876543210" });

    [Test]
    public Task Register_Refresh_Logout_OnlyWithTheCookie() => Run(async client =>
    {
        var registered = await Data(await Register(client));
        Assert.That(registered.TryGetProperty("refreshToken", out _), Is.False);
        Assert.That(registered.GetProperty("expiresAt").GetDateTime().ToUniversalTime(),
            Is.LessThan(DateTime.UtcNow.AddMinutes(16)), "a short access token");

        var refreshed = await Data(await client.PostAsync("/api/v1/auth/refresh", null));
        Assert.That(refreshed.GetProperty("user").GetProperty("email").GetString(), Is.EqualTo("driver@example.test"));
        Assert.That((await Get(client, "/api/v1/auth/profile", refreshed.GetProperty("accessToken").GetString())).StatusCode,
            Is.EqualTo(HttpStatusCode.OK));

        await Data(await client.PostAsync("/api/v1/auth/logout", null));
        Assert.That((await client.PostAsync("/api/v1/auth/refresh", null)).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    });

    [Test]
    public Task Roles_AreEnforced() => Run(async client =>
    {
        const string adminOnly = "/api/v1/admin/manager-applications";
        var driver = (await Data(await Register(client))).GetProperty("accessToken").GetString();
        var admin  = (await Data(await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "admin@example.test", password = "Admin@12345" }))).GetProperty("accessToken").GetString();

        Assert.That((await Get(client, adminOnly, null)).StatusCode,   Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await Get(client, adminOnly, driver)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await Get(client, adminOnly, admin)).StatusCode,  Is.EqualTo(HttpStatusCode.OK));
    });

    [Test]
    public Task Health_AndNoSwagger_OutsideDevelopment() => Run(async client =>
    {
        Assert.That((await client.GetAsync("/health/live")).StatusCode,  Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await client.GetAsync("/health/ready")).StatusCode, Is.EqualTo(HttpStatusCode.OK), "RabbitMQ away is only degraded");
        Assert.That((await client.GetAsync("/swagger/v1/swagger.json")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    });

    [Test]
    public Task AnUnknownEmail_AndAWrongPassword_GetTheSameAnswer() => Run(async client =>
    {
        await Register(client);
        Task<HttpResponseMessage> Login(string email) => client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "Wrong@1234" });

        var wrong   = await Login("driver@example.test");
        var unknown = await Login("nobody@example.test");

        Assert.That(unknown.StatusCode, Is.EqualTo(wrong.StatusCode).And.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await unknown.Content.ReadAsStringAsync(), Is.EqualTo(await wrong.Content.ReadAsStringAsync()));
    });
}
