using System.Diagnostics.Metrics;

namespace LagerFlow.Application.Common;

/// <summary>
/// Business metrics. Plain System.Diagnostics.Metrics, so the application layer doesn't depend
/// on OpenTelemetry - the infrastructure just subscribes to this meter by name.
/// </summary>
public static class AppMetrics
{
    public const string MeterName = "LagerFlow";
    private static readonly Meter Meter = new(MeterName);

    public static readonly Counter<long> OrdersPlaced = Meter.CreateCounter<long>("lagerflow.orders.placed", description: "Orders placed, by source");
    public static readonly Counter<double> Revenue = Meter.CreateCounter<double>("lagerflow.orders.value", unit: "DKK", description: "Value of placed orders");
    public static readonly Counter<long> OrderTransitions = Meter.CreateCounter<long>("lagerflow.orders.transitions", description: "Status changes, by new status");
    public static readonly Counter<long> StockConflicts = Meter.CreateCounter<long>("lagerflow.stock.concurrency_conflicts",
        description: "Two requests tried to take the same stock - optimistic concurrency kicked in");
}
