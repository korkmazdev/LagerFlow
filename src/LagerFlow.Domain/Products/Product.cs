using LagerFlow.Domain.Common;

namespace LagerFlow.Domain.Products;

public class Product
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Sku { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public decimal Price { get; private set; }
    public int StockQuantity { get; private set; }

    // Used by EF Core as a concurrency token. Two orders reserving the last
    // items at the same time should not both succeed.
    public byte[] RowVersion { get; private set; } = [];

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
    }

    public void Reserve(int quantity)
    {
        if (quantity <= 0) throw new DomainException("Quantity must be positive.");
        if (quantity > StockQuantity)
            throw new DomainException($"Not enough stock for {Sku}. Requested {quantity}, available {StockQuantity}.");

        StockQuantity -= quantity;
    }

    public void Release(int quantity) => StockQuantity += quantity;
}
