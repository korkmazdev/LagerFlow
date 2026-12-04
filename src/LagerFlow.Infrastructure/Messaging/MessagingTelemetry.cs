using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace LagerFlow.Infrastructure.Messaging;

/// <summary>
/// Traces and metrics for the event pipeline. The trace context travels in the outbox row and
/// then in the "traceparent" message header, so one trace shows: HTTP request -> SQL commit ->
/// outbox publish -> RabbitMQ -> consumer -> SQL.
/// </summary>
public static class MessagingTelemetry
{
    public const string Name = "LagerFlow.Messaging";

    public static readonly ActivitySource Source = new(Name);
    private static readonly Meter Meter = new(Name);

    public static readonly Counter<long> Published = Meter.CreateCounter<long>("lagerflow.outbox.published", description: "Events published from the outbox");
    public static readonly Counter<long> PublishFailures = Meter.CreateCounter<long>("lagerflow.outbox.publish_failures");
    public static readonly Histogram<double> OutboxLag = Meter.CreateHistogram<double>("lagerflow.outbox.lag", unit: "ms",
        description: "Time from commit to publish - how far behind the publisher is");
    public static readonly Counter<long> Consumed = Meter.CreateCounter<long>("lagerflow.events.consumed");
    public static readonly Counter<long> DeadLettered = Meter.CreateCounter<long>("lagerflow.events.dead_lettered");

    public static ActivityContext ParentFrom(string? traceParent) =>
        traceParent is not null && ActivityContext.TryParse(traceParent, null, out var ctx) ? ctx : default;
}
