using LagerFlow.Application.Common;
using LagerFlow.Infrastructure.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace LagerFlow.Infrastructure.Observability;

/// <summary>
/// Traces, metrics and logs via OpenTelemetry, shared by the API and the worker.
/// Exported over OTLP only when OTEL_EXPORTER_OTLP_ENDPOINT is set (docker-compose points it
/// at the Aspire dashboard), so tests and plain `dotnet run` don't need a collector.
/// Being vendor neutral, the same setup can ship to Azure Monitor, Grafana, Datadog etc.
/// </summary>
public static class TelemetryExtensions
{
    public static IServiceCollection AddTelemetry(
        this IServiceCollection services, ILoggingBuilder logging, IConfiguration config, string serviceName)
    {
        var exportOtlp = !string.IsNullOrWhiteSpace(config["OTEL_EXPORTER_OTLP_ENDPOINT"]);

        var otel = services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName, serviceVersion: typeof(TelemetryExtensions).Assembly.GetName().Version?.ToString()))
            .WithTracing(t => t
                .AddAspNetCoreInstrumentation(o =>
                {
                    // health checks every 10 s would drown out the interesting traces
                    o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health");
                })
                .AddHttpClientInstrumentation()
                .AddSqlClientInstrumentation()
                .AddSource(MessagingTelemetry.Name, "LagerFlow.Erp"))
            .WithMetrics(m => m
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter(MessagingTelemetry.Name, AppMetrics.MeterName));

        logging.AddOpenTelemetry(o =>
        {
            o.IncludeFormattedMessage = true;
            o.IncludeScopes = true;
        });

        if (exportOtlp) otel.UseOtlpExporter();
        return services;
    }
}
