using LagerFlow.Domain.Common;

namespace LagerFlow.Domain.Products;

public class Product : AggregateRoot
{
    /// <summary>Default reorder point for products where nobody set one.</summary>
    public const int LowStockThreshold = 10;

    // Warehouse location as aisle-rack-shelf, e.g. "A-03-2". Pick lists are sorted by it,
    // so the picker walks through the warehouse once instead of zig-zagging.
    private static readonly System.Text.RegularExpressions.Regex LocationFormat =
        new(@"^[A-Z]-\d{2}-\d$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private readonly List<StockMovement> _movements = [];

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Sku { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public decimal Price { get; private set; }
    public int StockQuantity { get; private set; }
    public string Category { get; private set; } = ProductCategory.Other;
    public string? Description { get; private set; }
    public string? Location { get; private set; }

    /// <summary>When stock falls below this, it's time to order more. Differs per product:
    /// 10 monitors is plenty, 10 cables is nothing.</summary>
    public int ReorderPoint { get; private set; } = LowStockThreshold;

    public bool IsBelowReorderPoint => StockQuantity < ReorderPoint;

    // Used by EF Core as a concurrency token. Two orders reserving the last
    // items at the same time should not both succeed.
    public byte[] RowVersion { get; private set; } = [];

    // Every change to StockQuantity goes through a method below that also
    // appends a movement, so the history always adds up to the current stock.
    // Note: this collection is normally NOT loaded - EF still inserts new items
    // added to it, we just never read the whole history through the product.
    public IReadOnlyCollection<StockMovement> Movements => _movements;

    private Product() { } // EF

    public Product(string sku, string name, decimal price, int initialStock,
        string category = ProductCategory.Other, string? location = null, int reorderPoint = LowStockThreshold,
        string? description = null)
    {
        if (string.IsNullOrWhiteSpace(sku)) throw new DomainException("SKU is required.");
        if (price < 0) throw new DomainException("Price cannot be negative.");
        if (initialStock < 0) throw new DomainException("Stock cannot be negative.");

        Sku = sku.Trim().ToUpperInvariant();
        Rename(name);
        Price = price;
        StockQuantity = initialStock;
        Categorize(category);
        MoveTo(location);
        SetReorderPoint(reorderPoint);
        Describe(description);

        if (initialStock > 0) Record(initialStock, StockMovementReason.Initial, null);
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Name is required.");
        Name = name.Trim();
    }

    public void Categorize(string category)
    {
        if (!ProductCategory.IsValid(category)) throw new DomainException($"Unknown category '{category}'.");
        Category = category;
    }

    public void Describe(string? description) =>
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    public void MoveTo(string? location)
    {
        if (string.IsNullOrWhiteSpace(location))
        {
            Location = null;
            return;
        }
        var normalized = location.Trim().ToUpperInvariant();
        if (!LocationFormat.IsMatch(normalized))
            throw new DomainException("Location must look like A-03-2 (aisle-rack-shelf).");
        Location = normalized;
    }

    public void SetReorderPoint(int reorderPoint)
    {
        if (reorderPoint < 0) throw new DomainException("Reorder point cannot be negative.");
        ReorderPoint = reorderPoint;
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
        if (before >= ReorderPoint && StockQuantity < ReorderPoint)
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
