using LagerFlow.Application.Common;
using LagerFlow.Application.Integration;
using LagerFlow.Application.Orders;
using LagerFlow.Domain.Common;
using LagerFlow.Domain.Orders;
using Microsoft.Extensions.Options;

namespace LagerFlow.Worker.Erp;

/// <summary>
/// Polls the ERP for new orders and imports them.
///
/// Flow per order: create in our db -> ack in ERP. If we crash between the two
/// the ERP will send the order again, and OrderService treats ExternalId as an
/// idempotency key, so we never end up with duplicates (at-least-once + idempotent = effectively once).
/// </summary>
public class ErpImportWorker(
    IServiceScopeFactory scopeFactory,
    ErpClient erp,
    IOptions<ErpOptions> options,
    ILogger<ErpImportWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(options.Value.PollIntervalSeconds);
        using var timer = new PeriodicTimer(interval);

        do
        {
            try
            {
                await ImportBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // ERP down even after retries, or circuit open. Don't kill the
                // worker, just try again on the next tick.
                logger.LogWarning(ex, "ERP import failed, will retry in {Interval}", interval);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public static readonly System.Diagnostics.ActivitySource Activity = new("LagerFlow.Erp");

    private async Task ImportBatchAsync(CancellationToken ct)
    {
        // one root span per poll, so the HTTP call and the per-order SQL show up as one trace
        using var activity = Activity.StartActivity("erp import");
        var pending = await erp.GetPendingOrdersAsync(ct);
        activity?.SetTag("lagerflow.erp.pending", pending.Count);
        if (pending.Count == 0) return;

        logger.LogInformation("Found {Count} pending ERP orders", pending.Count);

        foreach (var erpOrder in pending)
        {
            // new scope per order -> fresh DbContext, so one bad order can't
            // leave tracked entities behind that break the next one
            using var scope = scopeFactory.CreateScope();
            var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
            var request = new CreateOrderRequest(
                erpOrder.CustomerEmail,
                erpOrder.Lines.Select(l => new OrderLineRequest(l.Sku, l.Quantity)).ToList());

            try
            {
                var order = await orders.CreateAsync(request, OrderSource.Erp, erpOrder.OrderNumber, ct);
                logger.LogInformation("Imported ERP order {OrderNumber} as {OrderId}", erpOrder.OrderNumber, order.Id);
            }
            catch (DomainException ex)
            {
                // e.g. out of stock / unknown SKU. Retrying right away won't help, so park it in the
                // dead-letter table (an admin can retry it after restocking) and ack it below.
                logger.LogWarning("Rejected ERP order {OrderNumber}: {Reason}", erpOrder.OrderNumber, ex.Message);

                // fresh scope: the failed OrderService call may have left half-tracked entities behind
                using var dlqScope = scopeFactory.CreateScope();
                await dlqScope.ServiceProvider.GetRequiredService<FailedImportService>()
                    .RecordAsync(erpOrder.OrderNumber, request, ex.Message, ct);
            }
            catch (ConflictException)
            {
                // concurrency conflict on stock - leave it un-acked, next poll picks it up again
                logger.LogWarning("Concurrency conflict for {OrderNumber}, retrying next run", erpOrder.OrderNumber);
                continue;
            }

            await erp.AcknowledgeAsync(erpOrder.OrderNumber, ct);
        }
    }
}
