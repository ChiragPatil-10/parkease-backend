namespace ParkEase.Auth.API;

/// <summary>
/// The refresh token travels only in this cookie. Scripts cannot read it (HttpOnly), it is sent over HTTPS only
/// (Secure; browsers accept that on http://localhost too), only to the Auth paths, and never with a request that
/// another site started (SameSite). The Gateway also checks the Origin of such requests.
/// Strict needs the website and the API on the same site, such as parkease.example and api.parkease.example.
/// </summary>
public sealed class RefreshCookie(IConfiguration config)
{
    public const string Name = "parkease_refresh";
    public const string Path = "/api/v1/auth";

    private readonly SameSiteMode _sameSite = config.GetValue("RefreshCookie:SameSite", SameSiteMode.Strict);
    private readonly int          _days     = config.GetValue("Jwt:RefreshTokenExpiryDays", 30);

    public string? Read(HttpRequest request) => request.Cookies[Name];

    public void Write(HttpResponse response, string token)
        => response.Cookies.Append(Name, token, Options(TimeSpan.FromDays(_days)));

    public void Delete(HttpResponse response) => response.Cookies.Delete(Name, Options(null));

    private CookieOptions Options(TimeSpan? maxAge) => new()
    {
        HttpOnly = true, Secure = true, SameSite = _sameSite, Path = Path, MaxAge = maxAge, IsEssential = true
    };
}
