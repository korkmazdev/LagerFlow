using LagerFlow.Application.Abstractions;
using LagerFlow.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace LagerFlow.Application.Orders;

public record PickListLine(string? Location, string Sku, string Name, int Quantity, int OrderCount, int InStock);

public record PickList(DateTime GeneratedAtUtc, int OrderCount, int ItemCount, IReadOnlyList<PickListLine> Lines, IReadOnlyList<Guid> OrderIds);

/// <summary>
/// Batch picking: instead of walking the warehouse once per order, the picker gets one list
/// for all confirmed orders, summed per product and sorted by location (aisle, rack, shelf),
/// so it's a single walk. Packing per order happens afterwards at the packing table.
/// </summary>
public class PickListService(IAppDbContext db, TimeProvider clock)
{
    public async Task<PickList> ForConfirmedOrdersAsync(CancellationToken ct)
    {
        var orders = db.Orders.AsNoTracking().Where(o => o.Status == OrderStatus.Confirmed);

        var lines = await orders
            .SelectMany(o => o.Lines.Select(l => new { o.Id, l.ProductId, l.Quantity }))
            .GroupBy(x => x.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(x => x.Quantity), Orders = g.Select(x => x.Id).Distinct().Count() })
            .Join(db.Products, g => g.ProductId, p => p.Id, (g, p) =>
                new PickListLine(p.Location, p.Sku, p.Name, g.Quantity, g.Orders, p.StockQuantity))
            .ToListAsync(ct);

        var orderIds = await orders.OrderBy(o => o.CreatedAtUtc).Select(o => o.Id).ToListAsync(ct);

        // products without a location go last - someone has to go look for those
        var sorted = lines.OrderBy(l => l.Location is null).ThenBy(l => l.Location).ThenBy(l => l.Sku).ToList();
        return new PickList(clock.GetUtcNow().UtcDateTime, orderIds.Count, sorted.Sum(l => l.Quantity), sorted, orderIds);
    }
}
