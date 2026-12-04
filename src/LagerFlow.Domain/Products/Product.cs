using LagerFlow.Domain.Common;

namespace LagerFlow.Domain.Products;

public class Product : AggregateRoot
{
    public const int LowStockThreshold = 10;

    private readonly List<StockMovement> _movements = [];

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Sku { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public decimal Price { get; private set; }
    public int StockQuantity { get; private set; }

    // Used by EF Core as a concurrency token. Two orders reserving the last
    // items at the same time should not both succeed.
    public byte[] RowVersion { get; private set; } = [];

    // Every change to StockQuantity goes through a method below that also
    // appends a movement, so the history always adds up to the current stock.
    // Note: this collection is normally NOT loaded - EF still inserts new items
    // added to it, we just never read the whole history through the product.
    public IReadOnlyCollection<StockMovement> Movements => _movements;

    private Product() { } // EF

    public Product(string sku, string name, decimal price, int initialStock)
    {
        if (string.IsNullOrWhiteSpace(sku)) throw new DomainException("SKU is required.");
        if (price < 0) throw new DomainException("Price cannot be negative.");
        if (initialStock < 0) throw new DomainException("Stock cannot be negative.");

        Sku = sku.Trim().ToUpperInvariant();
        Rename(name);
        Price = price;
        StockQuantity = initialStock;

        if (initialStock > 0) Record(initialStock, StockMovementReason.Initial, null);
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Name is required.");
        Name = name.Trim();
    }

    public void ChangePrice(decimal newPrice)
    {
        if (newPrice < 0) throw new DomainException("Price cannot be negative.");
        Price = newPrice;
    }

    public void Restock(int quantity)
    {
        if (quantity <= 0) throw new DomainException("Restock quantity must be positive.");
        StockQuantity += quantity;
        Record(quantity, StockMovementReason.Restock, null);
    }

    public void Reserve(int quantity, Guid orderId)
    {
        if (quantity <= 0) throw new DomainException("Quantity must be positive.");
        if (quantity > StockQuantity)
            throw new DomainException($"Not enough stock for {Sku}. Requested {quantity}, available {StockQuantity}.");

        var before = StockQuantity;
        StockQuantity -= quantity;
        Record(-quantity, StockMovementReason.OrderReserved, orderId);

        // only when crossing the line, otherwise every sale below 10 would alert again
        if (before >= LowStockThreshold && StockQuantity < LowStockThreshold)
            Raise(new StockLow(Id, Sku, Name, StockQuantity));
    }

    public void Release(int quantity, Guid orderId)
    {
        StockQuantity += quantity;
        Record(quantity, StockMovementReason.OrderCancelled, orderId);
    }

    private void Record(int change, StockMovementReason reason, Guid? orderId) =>
        _movements.Add(new StockMovement(Id, change, StockQuantity, reason, orderId));
}
