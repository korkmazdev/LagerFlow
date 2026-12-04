using LagerFlow.Application.Abstractions;
using LagerFlow.Domain.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;

namespace LagerFlow.Application.Dashboard;

public record OrderStatsDto(int Total, int Pending, int Confirmed, int Shipped, int Cancelled);

public record DailyOrdersDto(DateOnly Date, int Orders, decimal Revenue);

public record LowStockDto(Guid Id, string Sku, string Name, int StockQuantity, int ReorderPoint);

public record DashboardDto(
    OrderStatsDto Orders,
    decimal RevenueTotal,
    decimal RevenueLast7Days,
    IReadOnlyList<DailyOrdersDto> Last7Days,
    IReadOnlyList<LowStockDto> LowStock,
    int OpenFailedImports);

public class DashboardService(IAppDbContext db, HybridCache cache, TimeProvider clock)
{
    /// <summary>Cache tag for everything derived from orders/products. Cleared by AppDbContext on every relevant save.</summary>
    public const string CacheTag = "dashboard";

    // The overview runs ~5 aggregate queries over all orders and is opened by every staff
    // member, often left open and refreshed. Invalidation on write keeps it correct; the
    // expiry is only a safety net.
    private static readonly HybridCacheEntryOptions CacheOptions = new()
    {
        Expiration = TimeSpan.FromMinutes(5),
        // short L1 lifetime: another process (the worker) may have invalidated the shared
        // Redis entry, and the in-memory copy here can't know about that until it expires
        LocalCacheExpiration = TimeSpan.FromSeconds(15)
    };

    public const int LowStockThreshold = Domain.Products.Product.LowStockThreshold;

    // Revenue = confirmed + shipped. Pending orders might still be cancelled.
    private static readonly OrderStatus[] Billable = [OrderStatus.Confirmed, OrderStatus.Shipped];

    /// <param name="customerEmail">null = all orders (admin), otherwise only that customer's.</param>
    public async Task<OrderStatsDto> GetOrderStatsAsync(string? customerEmail, CancellationToken ct)
    {
        // only the "all orders" version is shared between users and worth caching
        if (customerEmail is null)
            return await cache.GetOrCreateAsync("dashboard:order-stats", async token => await CountOrdersAsync(null, token),
                CacheOptions, [CacheTag], ct);
        return await CountOrdersAsync(customerEmail, ct);
    }

    private async Task<OrderStatsDto> CountOrdersAsync(string? customerEmail, CancellationToken ct)
    {
        var query = db.Orders.AsNoTracking();
        if (customerEmail is not null)
            query = query.Where(o => o.CustomerEmail == customerEmail.ToLowerInvariant());

        // one GROUP BY instead of a COUNT per status
        var counts = await query.GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, ct);

        int Get(OrderStatus s) => counts.GetValueOrDefault(s);
        return new OrderStatsDto(counts.Values.Sum(),
            Get(OrderStatus.Pending), Get(OrderStatus.Confirmed), Get(OrderStatus.Shipped), Get(OrderStatus.Cancelled));
    }

    public async Task<DashboardDto> GetAsync(CancellationToken ct) =>
        await cache.GetOrCreateAsync("dashboard:overview", async token => await ComputeAsync(token), CacheOptions, [CacheTag], ct);

    private async Task<DashboardDto> ComputeAsync(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var from = today.AddDays(-6).ToDateTime(TimeOnly.MinValue);

        var stats = await CountOrdersAsync(null, ct);

        var revenueTotal = await db.Orders.AsNoTracking()
            .Where(o => Billable.Contains(o.Status))
            .SelectMany(o => o.Lines)
            .SumAsync(l => (decimal?)l.UnitPrice * l.Quantity, ct) ?? 0;

        // Group by day in SQL. Orders count all statuses except cancelled,
        // revenue only billable ones.
        var perDay = await db.Orders.AsNoTracking()
            .Where(o => o.CreatedAtUtc >= from && o.Status != OrderStatus.Cancelled)
            .GroupBy(o => o.CreatedAtUtc.Date)
            .Select(g => new
            {
                Day = g.Key,
                Orders = g.Count(),
                Revenue = g.Where(o => Billable.Contains(o.Status))
                    .SelectMany(o => o.Lines).Sum(l => (decimal?)l.UnitPrice * l.Quantity) ?? 0
            })
            .ToListAsync(ct);

        // fill in days without orders so the chart always has 7 bars
        var last7 = Enumerable.Range(0, 7).Select(i => today.AddDays(i - 6)).Select(d =>
        {
            var hit = perDay.FirstOrDefault(x => DateOnly.FromDateTime(x.Day) == d);
            return new DailyOrdersDto(d, hit?.Orders ?? 0, hit?.Revenue ?? 0);
        }).ToList();

        var lowStock = await db.Products.AsNoTracking()
            .Where(p => p.StockQuantity < p.ReorderPoint)
            .OrderBy(p => p.StockQuantity).ThenBy(p => p.Name)
            .Take(10)
            .Select(p => new LowStockDto(p.Id, p.Sku, p.Name, p.StockQuantity, p.ReorderPoint))
            .ToListAsync(ct);

        var openFailures = await db.FailedErpImports.CountAsync(f => f.ResolvedAtUtc == null, ct);

        return new DashboardDto(stats, revenueTotal, last7.Sum(d => d.Revenue), last7, lowStock, openFailures);
    }
}
