using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Infrastructure.Options;

namespace ParkEase.Auth.Infrastructure.Services;

public sealed class GoogleOAuthService : IGoogleOAuthService
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly GoogleOAuthOptions _opts;

    public GoogleOAuthService(IHttpClientFactory httpFactory, IOptions<GoogleOAuthOptions> opts)
    {
        _httpFactory = httpFactory;
        _opts        = opts.Value;
    }

    public async Task<(string Email, string OAuthId, string FullName)> GetUserInfoAsync(
        string code, CancellationToken ct)
    {
        var http = _httpFactory.CreateClient("Google");

        var tokenRes = await http.PostAsJsonAsync("https://oauth2.googleapis.com/token", new
        {
            code,
            client_id     = _opts.ClientId,
            client_secret = _opts.ClientSecret,
            redirect_uri  = _opts.RedirectUri,
            grant_type    = "authorization_code"
        }, ct);

        tokenRes.EnsureSuccessStatusCode();
        var tokenData   = JsonDocument.Parse(await tokenRes.Content.ReadAsStringAsync(ct));
        var accessToken = tokenData.RootElement.GetProperty("access_token").GetString()!;

        http.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

        var infoRes = await http.GetAsync("https://www.googleapis.com/oauth2/v2/userinfo", ct);
        infoRes.EnsureSuccessStatusCode();
        var info = JsonDocument.Parse(await infoRes.Content.ReadAsStringAsync(ct)).RootElement;

        return (
            Email:    info.GetProperty("email").GetString()!.Trim().ToLowerInvariant(),
            OAuthId:  info.GetProperty("id").GetString()!,
            FullName: info.TryGetProperty("name", out var n) ? n.GetString()! : info.GetProperty("email").GetString()!
        );
    }
}