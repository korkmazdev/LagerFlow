using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using LagerFlow.Application.Products;
using LagerFlow.Domain.Users;
using LagerFlow.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OData;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OData.ModelBuilder;
using Microsoft.OpenApi;

namespace LagerFlow.Api.Extensions;

/// <summary>
/// One authorization policy per permission (see Domain/Users/Permissions.cs).
/// Controllers ask for a permission, never for a role name.
/// </summary>
public static class Policies
{
    public const string CatalogManage = Permissions.CatalogManage;
    public const string StockManage = Permissions.StockManage;
    public const string OrdersProcess = Permissions.OrdersProcess;
    public const string DashboardView = Permissions.DashboardView;
    public const string IntegrationManage = Permissions.IntegrationManage;
    public const string UsersManage = Permissions.UsersManage;
}

public static class RateLimitPolicies
{
    public const string Auth = "auth";
    public const string Refresh = "refresh";
}

public static class ServiceExtensions
{
    public static IServiceCollection AddApiControllers(this IServiceCollection services)
    {
        var odata = new ODataConventionModelBuilder();
        odata.EntitySet<ProductDto>("Products").EntityType.HasKey(p => p.Id);

        services.AddControllers()
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .AddOData(o => o
                .Select().Filter().OrderBy().Count()
                // Cap $top so nobody can pull the whole catalogue in one request.
                .SetMaxTop(100)
                .AddRouteComponents("odata", odata.GetEdmModel()));

        return services;
    }

    public static IServiceCollection AddJwtAuth(this IServiceCollection services, IConfiguration config)
    {
        var jwt = config.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
                  ?? throw new InvalidOperationException("Jwt section is missing.");

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256], // reject "alg: none" etc.
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30), // default is 5 min, too generous
                    RoleClaimType = ClaimTypes.Role,
                    NameClaimType = "email"
                };
            });

        var authz = services.AddAuthorizationBuilder()
            // Secure by default: every endpoint needs a valid token unless it says [AllowAnonymous].
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        // e.g. "stock.manage" -> RequireRole("Admin", "Warehouse")
        foreach (var permission in Permissions.All)
            authz.AddPolicy(permission, p => p.RequireRole(Permissions.RolesWith(permission)));

        return services;
    }

    public static IServiceCollection AddRateLimits(this IServiceCollection services, IConfiguration config)
    {
        var authLimit = config.GetValue("RateLimiting:AuthPermitLimit", 10);

        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Login/register: 10 attempts per minute per IP. Together with the
            // account lockout this makes password guessing impractical.
            o.AddPolicy(RateLimitPolicies.Auth, ctx =>
                RateLimitPartition.GetFixedWindowLimiter(
                    ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = authLimit, Window = TimeSpan.FromMinutes(1) }));

            // /refresh runs on every page load and whenever the 15 min access token
            // expires, so it can't share the strict login bucket - a few reloads would
            // lock the user out. Guessing a 256-bit refresh token isn't a real threat,
            // this limit is only there to stop hammering.
            o.AddPolicy(RateLimitPolicies.Refresh, ctx =>
                RateLimitPartition.GetFixedWindowLimiter(
                    ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));

            // Everything else: generous global limit per user (or IP if anonymous).
            o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
                RateLimitPartition.GetTokenBucketLimiter(
                    ctx.User.FindFirstValue("sub") ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = 100,
                        TokensPerPeriod = 50,
                        ReplenishmentPeriod = TimeSpan.FromSeconds(10)
                    }));
        });
        return services;
    }

    public static IServiceCollection AddSwaggerWithJwt(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc("v1", new OpenApiInfo { Title = "LagerFlow API", Version = "v1" });
            c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Paste the access token from /api/auth/login"
            });
            // Microsoft.OpenApi 2.x: requirements point at the scheme through a reference object
            c.AddSecurityRequirement(doc => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", doc)] = []
            });
        });
        return services;
    }
}
