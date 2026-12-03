namespace LagerFlow.Domain.Products;

public enum StockMovementReason
{
    Initial = 0,
    Restock = 1,
    OrderReserved = 2,
    OrderCancelled = 3
}

/// <summary>
/// One line in a product's stock ledger. Append-only: never updated or deleted,
/// so it works as an audit trail ("why do we have 3 left?").
/// </summary>
public class StockMovement
{
    public long Id { get; private set; }
    public Guid ProductId { get; private set; }

    /// <summary>Positive = stock in, negative = stock out.</summary>
    public int Change { get; private set; }

    /// <summary>Stock level right after this movement. Handy for showing history without summing.</summary>
    public int StockAfter { get; private set; }

    public StockMovementReason Reason { get; private set; }
    public Guid? OrderId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; } = DateTime.UtcNow;

    /// <summary>Email of the user, or "erp-import" for the worker. Filled in by the DbContext on save.</summary>
    public string CreatedBy { get; private set; } = "system";

    private StockMovement() { } // EF

    internal StockMovement(Guid productId, int change, int stockAfter, StockMovementReason reason, Guid? orderId)
    {
        ProductId = productId;
        Change = change;
        StockAfter = stockAfter;
        Reason = reason;
        OrderId = orderId;
    }

    public void SetCreatedBy(string who) => CreatedBy = who;
}
