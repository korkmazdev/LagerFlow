using LagerFlow.Application.Abstractions;
using LagerFlow.Application.Notifications;
using LagerFlow.Infrastructure.Messaging;
using LagerFlow.Infrastructure.Persistence;
using LagerFlow.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LagerFlow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var connectionString = config.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");

        services.AddDbContext<AppDbContext>(o =>
            o.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure(3)));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddScoped<IPasswordHasher, PasswordHasher>();

        // HybridCache = in-process L1 + optional distributed L2, with stampede protection
        // (100 requests for a cold key run the query once). With Redis configured, the API and
        // the worker share the L2 and tag invalidations; without it (tests, quick local runs)
        // it is just an in-memory cache.
        var redis = config.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redis))
            services.AddStackExchangeRedisCache(o =>
            {
                o.Configuration = redis;
                o.InstanceName = "lagerflow:";
            });
        services.AddHybridCache(o => o.MaximumPayloadBytes = 1024 * 1024);
        return services;
    }

    // Only the API issues tokens, so the worker doesn't need a signing key.
    public static IServiceCollection AddTokenIssuing(this IServiceCollection services, IConfiguration config)
    {
        services.AddOptions<JwtOptions>()
            .Bind(config.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart(); // fail fast on startup instead of on first login

        services.AddSingleton<ITokenService, TokenService>();

        services.AddOptions<MfaOptions>()
            .Bind(config.GetSection(MfaOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();
        return services;
    }

    /// <summary>
    /// Outbox publisher + event consumers. Only the worker runs these - the API just writes
    /// events to the outbox table, so it keeps working (and stays fast) when RabbitMQ is down.
    /// </summary>
    public static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration config)
    {
        services.AddOptions<RabbitMqOptions>()
            .Bind(config.GetSection(RabbitMqOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<RabbitMqConnection>();
        services.AddHostedService<OutboxPublisher>();

        services.AddHostedService<EventConsumer<NotificationHandler>>();
        return services;
    }
}
