using System.Security.Claims;

namespace LagerFlow.Api.Security;

/// <summary>
/// The refresh token cookie.
///
/// - HttpOnly: JavaScript can't read it, so an XSS bug can't steal it.
/// - SameSite=Strict: the browser doesn't send it on requests started from other sites.
/// - Path=/api/auth: only sent to the auth endpoints, not with every API call.
/// - Secure: HTTPS only. Browsers make an exception for http://localhost, which keeps local dev working.
///
/// On top of SameSite, the cookie endpoints require a custom header. A plain HTML form
/// on another site can't set custom headers, and a cross-origin fetch with one triggers a
/// CORS preflight that our CORS policy rejects - so a CSRF attempt can't reach /refresh.
/// </summary>
public static class RefreshCookie
{
    public const string Name = "lf_refresh";
    public const string ClientHeader = "X-LagerFlow-Client";

    public static string? Read(HttpRequest request) => request.Cookies[Name];

    public static bool HasClientHeader(HttpRequest request) => request.Headers.ContainsKey(ClientHeader);

    public static void Write(HttpResponse response, string token, DateTime expiresAtUtc, bool isHttps) =>
        response.Cookies.Append(Name, token, Options(expiresAtUtc, isHttps));

    public static void Delete(HttpResponse response) =>
        response.Cookies.Delete(Name, Options(DateTime.UnixEpoch, secure: true));

    private static CookieOptions Options(DateTime expiresAtUtc, bool secure) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/api/auth",
        Expires = expiresAtUtc,
        IsEssential = true
    };
}

public static class ClaimsPrincipalExtensions
{
    public static Guid GetUserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst("sub")?.Value, out var id)
            ? id
            : throw new UnauthorizedAccessException("Token has no subject.");
}
