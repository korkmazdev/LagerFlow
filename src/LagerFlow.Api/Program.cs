using LagerFlow.Api.Extensions;
using LagerFlow.Api.Middleware;
using LagerFlow.Api.Security;
using LagerFlow.Application.Abstractions;
using LagerFlow.Application;
using LagerFlow.Infrastructure;
using LagerFlow.Infrastructure.Observability;
using LagerFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.HttpOverrides;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// writeToProviders: Serilog events also reach the OpenTelemetry logger, so logs show up
// next to the traces they belong to (same trace id) in the dashboard.
builder.Host.UseSerilog((ctx, cfg) => cfg.ReadFrom.Configuration(ctx.Configuration), writeToProviders: true);

// Don't advertise "Server: Kestrel" in every response.
builder.WebHost.ConfigureKestrel(o =>
{
    o.AddServerHeader = false;
    o.Limits.MaxRequestBodySize = 1 * 1024 * 1024; // 1 MB is plenty for this API
});

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddTokenIssuing(builder.Configuration)
    .AddTelemetry(builder.Logging, builder.Configuration, "lagerflow-api");

builder.Services
    .AddApiControllers()
    .AddJwtAuth(builder.Configuration)
    .AddRateLimits(builder.Configuration)
    .AddCorsPolicy(builder.Configuration)
    .AddSwaggerWithJwt();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");

// Behind nginx every request comes from the proxy's IP. Without this the login
// rate limit (per IP) would be shared by ALL users. Only trust X-Forwarded-For
// from the networks listed in config (the docker network), never from anyone.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // 1 behind nginx in docker compose; 2 in Azure (ingress -> nginx -> ingress -> api)
    o.ForwardLimit = builder.Configuration.GetValue("ForwardedHeaders:ForwardLimit", 1);
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
    foreach (var cidr in builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [])
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(cidr));
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseSecurityHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// Development always migrates. Elsewhere only when asked: fine for the single-instance demo in
// Azure, but with several instances you'd rather run a migration bundle from the pipeline.
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
    await app.Services.ApplyMigrationsAndSeedAsync(app.Configuration);

app.UseSerilogRequestLogging();
app.UseCors(CorsExtensions.PolicyName);
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();

app.Run();

// Needed so WebApplicationFactory<Program> can see the class in integration tests.
public partial class Program;
