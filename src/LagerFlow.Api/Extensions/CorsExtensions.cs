namespace LagerFlow.Api.Extensions;

public static class CorsExtensions
{
    public const string PolicyName = "frontend";

    public static IServiceCollection AddCorsPolicy(this IServiceCollection services, IConfiguration config)
    {
        // Explicit list of origins - never AllowAnyOrigin on an API that takes tokens.
        var origins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

        // AllowCredentials is needed so a dev frontend on another port can send the
        // refresh cookie. That's only safe together with an explicit origin list -
        // ASP.NET Core refuses AllowAnyOrigin + AllowCredentials for exactly this reason.
        services.AddCors(o => o.AddPolicy(PolicyName, p => p
            .WithOrigins(origins)
            .WithMethods("GET", "POST", "PUT")
            .WithHeaders("Authorization", "Content-Type", Security.RefreshCookie.ClientHeader)
            .AllowCredentials()
            .SetPreflightMaxAge(TimeSpan.FromMinutes(10))));

        return services;
    }
}
