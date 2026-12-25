using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;
using ParkEase.Booking.API.Controllers;

namespace ParkEase.Booking.Tests;

/// <summary>The whole Booking service in memory: who gets 401, who 403, and who an answer.</summary>
[TestFixture]
public class BookingApiRolesTests
{
    private const string Secret = "placeholder-not-a-real-secret-placeholder-1234567890";

    private static string Token(string role, string secret = Secret, int minutes = 5)
    {
        var key = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)), SecurityAlgorithms.HmacSha256);
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken("ParkEase.Auth", "ParkEase",
            [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)],
            notBefore: DateTime.UtcNow.AddHours(-2), expires: DateTime.UtcNow.AddMinutes(minutes), signingCredentials: key));
    }

    [Test]
    public Task RolesAndTokens_AreChecked() => TempPostgres.RunAsync(async cs =>
    {
        await using var factory = new WebApplicationFactory<BookingController>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:DefaultConnection", cs);
            b.UseSetting("Jwt:Secret", Secret);
            b.UseSetting("InternalApi:ServiceKey", "placeholder");
        });
        using var client = factory.CreateClient();

        async Task<HttpStatusCode> Get(string path, string? token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return (await client.SendAsync(request)).StatusCode;
        }

        const string mine = "/api/bookings/my?page=1&pageSize=10&status=Confirmed";
        var lot = $"/api/bookings/lot/{Guid.NewGuid()}";
        Assert.Multiple(async () =>
        {
            Assert.That(await Get(mine, null),                                     Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(await Get(mine, Token("Driver", secret: new string('x', 50))), Is.EqualTo(HttpStatusCode.Unauthorized), "signed by someone else");
            Assert.That(await Get(mine, Token("Driver", minutes: -10)),            Is.EqualTo(HttpStatusCode.Unauthorized), "expired");
            Assert.That(await Get(mine, Token("Manager")),                         Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(await Get(lot, Token("Driver")),                           Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(await Get(mine, Token("Driver")),                          Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await Get("/api/bookings/my?status=nonsense", Token("Driver")), Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await Get($"/internal/bookings/vehicle/{Guid.NewGuid()}/active-count", Token("Admin")),
                Is.EqualTo(HttpStatusCode.Unauthorized), "needs the internal key");
        });
    });
}
