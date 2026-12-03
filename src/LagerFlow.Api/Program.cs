using LagerFlow.Api.Extensions;
using LagerFlow.Api.Middleware;
using LagerFlow.Api.Security;
using LagerFlow.Application.Abstractions;
using LagerFlow.Application;
using LagerFlow.Infrastructure;
using LagerFlow.Infrastructure.Persistence;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, cfg) => cfg.ReadFrom.Configuration(ctx.Configuration));

// Don't advertise "Server: Kestrel" in every response.
builder.WebHost.ConfigureKestrel(o =>
{
    o.AddServerHeader = false;
    o.Limits.MaxRequestBodySize = 1 * 1024 * 1024; // 1 MB is plenty for this API
});

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddTokenIssuing(builder.Configuration);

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

var app = builder.Build();

app.UseExceptionHandler();
app.UseSecurityHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    await app.Services.ApplyMigrationsAndSeedAsync(app.Configuration);
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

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
