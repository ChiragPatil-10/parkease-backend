using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Moq;
using ParkEase.Auth.API;
using ParkEase.Auth.API.Controllers;
using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Application.Interface;

namespace ParkEase.Auth.Tests;

internal static class TestCookie
{
    public static RefreshCookie Default => new(new ConfigurationBuilder().Build());
}

/// <summary>The refresh token reaches the browser only as a cookie that scripts cannot read.</summary>
[TestFixture]
public class SessionCookieTests
{
    private readonly Mock<IAuthService> _auth = new();
    private AuthController _controller = null!;

    private static AuthResponse Session(string refresh) => new("access", refresh, DateTime.UtcNow.AddMinutes(15),
        new UserDto(Guid.NewGuid(), "Test", "t@example.test", "Driver", null, null));

    [SetUp]
    public void SetUp()
    {
        _auth.Reset();
        _controller = new AuthController(_auth.Object, Mock.Of<IPasswordResetService>(), TestCookie.Default)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    private string SetCookie => _controller.Response.Headers.SetCookie.ToString();
    private void HasCookie(string value) => _controller.Request.Headers.Cookie = $"{RefreshCookie.Name}={value}";

    [Test]
    public async Task Login_SetsAProtectedCookie_AndKeepsTheTokenOutOfTheJson()
    {
        _auth.Setup(a => a.LoginAsync(It.IsAny<LoginRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(Session("secret-1"));

        var result = (OkObjectResult)await _controller.Login(new LoginRequest("t@example.test", "x"), default);

        Assert.Multiple(() =>
        {
            Assert.That(SetCookie, Does.Contain("secret-1").And.Contains("httponly").And.Contains("secure")
                .And.Contains("samesite=strict").And.Contains("path=/api/v1/auth"));
            Assert.That(System.Text.Json.JsonSerializer.Serialize(result.Value), Does.Not.Contain("secret-1"));
        });
    }

    [Test]
    public async Task Refresh_ExchangesTheCookie()
    {
        HasCookie("secret-1");
        _auth.Setup(a => a.RefreshTokenAsync("secret-1", It.IsAny<CancellationToken>())).ReturnsAsync(Session("secret-2"));

        Assert.That(await _controller.Refresh(default), Is.TypeOf<OkObjectResult>());
        Assert.That(SetCookie, Does.Contain("secret-2"));
    }

    [Test]
    public async Task Refresh_WhenTheSessionEnded_RemovesTheCookie()
    {
        HasCookie("old");
        _auth.Setup(a => a.RefreshTokenAsync("old", It.IsAny<CancellationToken>())).ThrowsAsync(new UnauthorizedAccessException("ended"));

        Assert.That(await _controller.Refresh(default), Is.TypeOf<UnauthorizedObjectResult>());
        Assert.That(SetCookie, Does.Contain("expires=Thu, 01 Jan 1970"));
    }

    [Test]
    public async Task Refresh_WithoutACookie_Is401()
        => Assert.That(await _controller.Refresh(default), Is.TypeOf<UnauthorizedObjectResult>());

    [Test]
    public async Task Logout_EndsTheSession_AndRemovesTheCookie_AlsoWithoutOne()
    {
        Assert.That(await _controller.Logout(default), Is.TypeOf<OkObjectResult>());

        HasCookie("secret-1");
        await _controller.Logout(default);

        _auth.Verify(a => a.LogoutAsync("secret-1", It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(SetCookie, Does.Contain("expires=Thu, 01 Jan 1970"));
    }
}
