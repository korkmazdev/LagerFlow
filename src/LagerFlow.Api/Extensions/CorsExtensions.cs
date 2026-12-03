namespace LagerFlow.Api.Extensions;

public static class CorsExtensions
{
    public const string PolicyName = "frontend";

    public static IServiceCollection AddCorsPolicy(this IServiceCollection services, IConfiguration config)
    {
        // Explicit list of origins - never AllowAnyOrigin on an API that takes tokens.
        var origins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

        services.AddCors(o => o.AddPolicy(PolicyName, p => p
            .WithOrigins(origins)
            .WithMethods("GET", "POST", "PUT")
            .WithHeaders("Authorization", "Content-Type")));

        return services;
    }
}
