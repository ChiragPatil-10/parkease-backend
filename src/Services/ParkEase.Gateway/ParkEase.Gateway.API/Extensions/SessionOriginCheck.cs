namespace ParkEase.Gateway.API.Extensions;

/// <summary>
/// Refresh and logout are the only requests a browser authenticates by itself, with the refresh cookie. A page of
/// another website must not be able to send them, so an Origin that is not one of ours is refused. The cookie is
/// SameSite=Strict as well; this also covers other hosts of the same site. Requests without an Origin do not come
/// from a script in a browser.
/// </summary>
public sealed class SessionOriginCheck(RequestDelegate next, IConfiguration config)
{
    private readonly HashSet<string> _allowed = new(
        config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [], StringComparer.OrdinalIgnoreCase);

    public Task InvokeAsync(HttpContext context)
    {
        var origin = context.Request.Headers.Origin.ToString();
        if (origin.Length == 0 || _allowed.Contains(origin) || !UsesTheCookie(context.Request))
            return next(context);

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return context.Response.WriteAsJsonAsync(new
        {
            success = false, message = "This website may not use ParkEase sessions.", data = (object?)null, errors = (object?)null
        });
    }

    private static bool UsesTheCookie(HttpRequest request) =>
        !HttpMethods.IsOptions(request.Method) &&
        (request.Path.StartsWithSegments("/api/v1/auth/refresh") || request.Path.StartsWithSegments("/api/v1/auth/logout"));
}
