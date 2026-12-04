using LagerFlow.Domain.Common;

namespace LagerFlow.Domain.Products;

/// <summary>Raised once when stock drops below the threshold, not on every sale below it.</summary>
public record StockLow(Guid ProductId, string Sku, string Name, int StockQuantity) : IDomainEvent
{
    public static string EventType => "stock.low";
}
