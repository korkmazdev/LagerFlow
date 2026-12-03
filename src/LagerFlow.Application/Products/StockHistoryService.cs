using LagerFlow.Application.Abstractions;
using LagerFlow.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace LagerFlow.Application.Products;

public record StockMovementDto(
    long Id, int Change, int StockAfter, string Reason, Guid? OrderId, DateTime CreatedAtUtc, string CreatedBy);

public class StockHistoryService(IAppDbContext db)
{
    public async Task<IReadOnlyList<StockMovementDto>> GetAsync(Guid productId, int take, CancellationToken ct)
    {
        if (!await db.Products.AnyAsync(p => p.Id == productId, ct))
            throw new NotFoundException("Product", productId);

        return await db.StockMovements.AsNoTracking()
            .Where(m => m.ProductId == productId)
            .OrderByDescending(m => m.Id) // identity column -> insertion order, cheaper than sorting on a date
            .Take(Math.Clamp(take, 1, 200))
            .Select(m => new StockMovementDto(
                m.Id, m.Change, m.StockAfter, m.Reason.ToString(), m.OrderId, m.CreatedAtUtc, m.CreatedBy))
            .ToListAsync(ct);
    }
}
