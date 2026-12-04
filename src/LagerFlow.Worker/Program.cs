using LagerFlow.Application;
using LagerFlow.Application.Abstractions;
using LagerFlow.Infrastructure;
using LagerFlow.Infrastructure.Observability;
using LagerFlow.Worker;
using LagerFlow.Worker.Erp;
using Microsoft.Extensions.Options;

var builder = Host.CreateApplicationBuilder(args);

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddMessaging(builder.Configuration)
    .AddTelemetry(builder.Logging, builder.Configuration, "lagerflow-worker");

builder.Services.AddSingleton<ICurrentUser, WorkerCurrentUser>();

builder.Services.AddOptions<ErpOptions>()
    .Bind(builder.Configuration.GetSection(ErpOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddHttpClient<ErpClient>((sp, http) =>
    {
        var opt = sp.GetRequiredService<IOptions<ErpOptions>>().Value;
        http.BaseAddress = new Uri(opt.BaseUrl.TrimEnd('/') + "/");
        http.DefaultRequestHeaders.Add("X-Api-Key", opt.ApiKey);
    })
    // retry with exponential backoff + jitter, per-attempt timeout and a circuit breaker.
    // Defaults are sensible, see Microsoft.Extensions.Http.Resilience docs.
    .AddStandardResilienceHandler();

builder.Services.AddHostedService<ErpImportWorker>();

builder.Build().Run();
