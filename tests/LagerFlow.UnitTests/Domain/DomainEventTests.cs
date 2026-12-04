using LagerFlow.Domain.Orders;
using LagerFlow.Domain.Products;

namespace LagerFlow.UnitTests.Domain;

public class DomainEventTests
{
    [Fact]
    public void Stock_low_is_raised_once_when_crossing_the_threshold()
    {
        var product = new Product("SKU-1", "Mouse", 100m, initialStock: 12);
        var orderId = Guid.NewGuid();

        product.Reserve(2, orderId);  // 12 -> 10: still at the threshold
        Assert.Empty(product.DomainEvents);

        product.Reserve(1, orderId);  // 10 -> 9: crosses it
        product.Reserve(1, orderId);  // 9 -> 8: already below, no new alert

        var e = Assert.Single(product.DomainEvents.OfType<StockLow>());
        Assert.Equal(9, e.StockQuantity);
    }

    [Fact]
    public void Order_lifecycle_raises_one_event_per_step()
    {
        var order = new Order("kunde@test.dk", OrderSource.Api);
        order.AddLine(new Product("SKU-2", "Keyboard", 50m, 100), 1);

        order.Place();
        order.Confirm();
        order.Ship();

        Assert.Collection(order.DomainEvents,
            e => Assert.IsType<OrderPlaced>(e),
            e => Assert.IsType<OrderConfirmed>(e),
            e => Assert.IsType<OrderShipped>(e));
    }
}
