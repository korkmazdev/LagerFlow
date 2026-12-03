namespace LagerFlow.Api.Middleware;

public static class SecurityHeaders
{
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (ctx, next) =>
        {
            var h = ctx.Response.Headers;
            h["X-Content-Type-Options"] = "nosniff";
            h["X-Frame-Options"] = "DENY";
            h["Referrer-Policy"] = "no-referrer";

            // The API only returns JSON. Swagger UI needs inline scripts/styles,
            // so it gets a looser policy (it's only enabled in Development anyway).
            h["Content-Security-Policy"] = ctx.Request.Path.StartsWithSegments("/swagger")
                ? "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data:"
                : "default-src 'none'; frame-ancestors 'none'";

            await next();
        });
}
