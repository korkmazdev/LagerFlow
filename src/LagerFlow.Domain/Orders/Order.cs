using LagerFlow.Domain.Common;
using LagerFlow.Domain.Products;

namespace LagerFlow.Domain.Orders;

public enum OrderStatus
{
    Pending = 0,
    Confirmed = 1,
    Shipped = 2,
    Cancelled = 3
}

public enum OrderSource
{
    Api = 0,
    Erp = 1
}

public class Order : AggregateRoot
{
    private readonly List<OrderLine> _lines = [];
    private readonly List<OrderStatusChange> _history = [];

    public Guid Id { get; private set; } = Guid.NewGuid();

    // Id from the system the order came from (e.g. the ERP order number).
    // Unique index in the db -> importing the same order twice is a no-op.
    public string? ExternalId { get; private set; }
    public OrderSource Source { get; private set; }
    public string CustomerEmail { get; private set; } = null!;
    public OrderStatus Status { get; private set; } = OrderStatus.Pending;
    public DateTime CreatedAtUtc { get; private set; } = DateTime.UtcNow;

    public IReadOnlyCollection<OrderLine> Lines => _lines;

    /// <summary>Every status the order has had, oldest first. Status alone can't say when it was shipped.</summary>
    public IReadOnlyCollection<OrderStatusChange> History => _history;
    public decimal Total => _lines.Sum(l => l.UnitPrice * l.Quantity);

    private Order() { } // EF

    public Order(string customerEmail, OrderSource source, string? externalId = null)
    {
        if (string.IsNullOrWhiteSpace(customerEmail)) throw new DomainException("Customer email is required.");

        CustomerEmail = customerEmail.Trim().ToLowerInvariant();
        Source = source;
        ExternalId = externalId;
    }

    public void AddLine(Product product, int quantity)
    {
        if (Status != OrderStatus.Pending) throw new DomainException("Only pending orders can be changed.");

        product.Reserve(quantity, Id);

        // Price is copied on purpose - changing the product price later
        // must not change what the customer already agreed to pay.
        var existing = _lines.FirstOrDefault(l => l.ProductId == product.Id);
        if (existing is not null)
            existing.Increase(quantity);
        else
            _lines.Add(new OrderLine(product.Id, product.Sku, product.Price, quantity));
    }

    /// <summary>Called once all lines are added - the order is now real.</summary>
    public void Place()
    {
        if (_lines.Count == 0) throw new DomainException("An order needs at least one line.");
        _history.Add(new OrderStatusChange(OrderStatus.Pending));
        Raise(new OrderPlaced(Id, CustomerEmail, Total, Source.ToString()));
    }

    public void Confirm()
    {
        if (Status != OrderStatus.Pending) throw new DomainException($"Cannot confirm an order that is {Status}.");
        if (_lines.Count == 0) throw new DomainException("Cannot confirm an empty order.");
        ChangeStatus(OrderStatus.Confirmed);
        Raise(new OrderConfirmed(Id, CustomerEmail));
    }

    public void Ship()
    {
        if (Status != OrderStatus.Confirmed) throw new DomainException("Only confirmed orders can be shipped.");
        ChangeStatus(OrderStatus.Shipped);
        Raise(new OrderShipped(Id, CustomerEmail));
    }

    private void ChangeStatus(OrderStatus status)
    {
        Status = status;
        _history.Add(new OrderStatusChange(status));
    }

    /// <summary>Cancels the order. Caller must give back the stock (see OrderService).</summary>
    public void Cancel()
    {
        if (Status is OrderStatus.Shipped or OrderStatus.Cancelled)
            throw new DomainException($"Cannot cancel an order that is {Status}.");
        ChangeStatus(OrderStatus.Cancelled);
        Raise(new OrderCancelled(Id, CustomerEmail));
    }
}

public class OrderStatusChange
{
    public long Id { get; private set; }
    public OrderStatus Status { get; private set; }
    public DateTime AtUtc { get; private set; } = DateTime.UtcNow;

    // Filled in by the DbContext when saved (like StockMovement.CreatedBy), so the domain
    // doesn't need to know who is logged in. "system" for the ERP import.
    public string ChangedBy { get; private set; } = "system";

    private OrderStatusChange() { } // EF

    internal OrderStatusChange(OrderStatus status) => Status = status;

    public void SetChangedBy(string who) => ChangedBy = who;
}

public class OrderLine
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid ProductId { get; private set; }
    public string Sku { get; private set; } = null!;
    public decimal UnitPrice { get; private set; }
    public int Quantity { get; private set; }

    private OrderLine() { } // EF

    internal OrderLine(Guid productId, string sku, decimal unitPrice, int quantity)
    {
        ProductId = productId;
        Sku = sku;
        UnitPrice = unitPrice;
        Quantity = quantity;
    }

    internal void Increase(int quantity) => Quantity += quantity;
}
