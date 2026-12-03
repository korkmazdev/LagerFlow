using LagerFlow.Domain.Orders;
using LagerFlow.Domain.Products;

namespace LagerFlow.UnitTests.Domain;

public class StockMovementTests
{
    [Fact]
    public void Every_stock_change_is_recorded_and_the_ledger_adds_up()
    {
        var product = new Product("MS-02", "Mouse", 349m, initialStock: 10);
        var order = new Order("a@b.dk", OrderSource.Api);

        order.AddLine(product, 4);   // -4
        product.Restock(5);          // +5
        product.Release(4, order.Id); // +4 (cancel)

        var m = product.Movements.ToList();
        Assert.Equal(
            [StockMovementReason.Initial, StockMovementReason.OrderReserved, StockMovementReason.Restock, StockMovementReason.OrderCancelled],
            m.Select(x => x.Reason));
        Assert.Equal([10, -4, 5, 4], m.Select(x => x.Change));
        Assert.Equal(product.StockQuantity, m.Sum(x => x.Change));
        Assert.Equal(product.StockQuantity, m[^1].StockAfter);
        Assert.Equal(order.Id, m[1].OrderId);
    }

    [Fact]
    public void Failed_reservation_records_nothing()
    {
        var product = new Product("MS-02", "Mouse", 349m, initialStock: 1);
        Assert.ThrowsAny<Exception>(() => product.Reserve(5, Guid.NewGuid()));
        Assert.Single(product.Movements); // only the opening balance
    }

    [Fact]
    public void Product_without_initial_stock_has_no_opening_movement()
    {
        Assert.Empty(new Product("X-1", "Empty", 1m, 0).Movements);
    }
}
