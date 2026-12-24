using System.Net;
using Microsoft.Extensions.Options;
using Moq;
using ParkEase.Auth.Infrastructure.Options;
using ParkEase.Auth.Infrastructure.Services;

namespace ParkEase.Auth.Tests.Unit;

/// <summary>What Google's answers turn into. Google itself is never called (BE-017, BE-031).</summary>
[TestFixture]
public class GoogleSignInTests
{
    private sealed class FakeGoogle(HttpStatusCode tokenStatus, string userInfo) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(request.RequestUri!.AbsolutePath == "/token"
                ? new HttpResponseMessage(tokenStatus) { Content = new StringContent("{\"access_token\":\"t\"}") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(userInfo) });
    }

    private static Task<(string Email, string OAuthId, string FullName)> SignIn(
        HttpStatusCode tokenStatus = HttpStatusCode.OK, string userInfo = "{}")
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient("Google")).Returns(new HttpClient(new FakeGoogle(tokenStatus, userInfo)));
        return new GoogleOAuthService(factory.Object, Options.Create(new GoogleOAuthOptions()))
            .GetUserInfoAsync("code", default);
    }

    [Test]
    public void ABadCode_IsARefusedSignIn()
        => Assert.ThrowsAsync<UnauthorizedAccessException>(() => SignIn(HttpStatusCode.BadRequest));

    [TestCase(HttpStatusCode.Unauthorized)]
    [TestCase(HttpStatusCode.ServiceUnavailable)]
    public void AnOutageOrOurOwnMisconfiguration_StaysAServerError(HttpStatusCode status)
        => Assert.ThrowsAsync<HttpRequestException>(() => SignIn(status));

    [TestCase("{\"id\":\"1\",\"email\":\"a@example.test\",\"verified_email\":false}")]
    [TestCase("{\"id\":\"1\",\"email\":\"a@example.test\"}")]
    public void AnUnverifiedEmail_IsRefused(string userInfo)
        => Assert.ThrowsAsync<UnauthorizedAccessException>(() => SignIn(userInfo: userInfo));

    [Test]
    public async Task AVerifiedEmail_IsAccepted()
    {
        var (email, id, name) = await SignIn(
            userInfo: "{\"id\":\"1\",\"email\":\"A@example.test\",\"verified_email\":true,\"name\":\"Ann\"}");

        Assert.That((email, id, name), Is.EqualTo(("a@example.test", "1", "Ann")));
    }
}
