using LagerFlow.Domain.Common;
using LagerFlow.Domain.Orders;
using LagerFlow.Domain.Products;

namespace LagerFlow.UnitTests.Domain;

public class OrderTests
{
    private static Product Keyboard(int stock = 10) => new("kb-01", "Mechanical keyboard", 799m, stock);

    [Fact]
    public void AddLine_reserves_stock_and_copies_price()
    {
        var product = Keyboard();
        var order = new Order("Test@Example.com", OrderSource.Api);

        order.AddLine(product, 3);
        product.ChangePrice(999m); // later price change should not affect the order

        Assert.Equal(7, product.StockQuantity);
        Assert.Equal(3 * 799m, order.Total);
        Assert.Equal("test@example.com", order.CustomerEmail);
    }

    [Fact]
    public void AddLine_same_product_twice_merges_lines()
    {
        var product = Keyboard();
        var order = new Order("a@b.dk", OrderSource.Api);

        order.AddLine(product, 1);
        order.AddLine(product, 2);

        var line = Assert.Single(order.Lines);
        Assert.Equal(3, line.Quantity);
    }

    [Fact]
    public void AddLine_throws_when_not_enough_stock()
    {
        var product = Keyboard(stock: 2);
        var order = new Order("a@b.dk", OrderSource.Api);

        var ex = Assert.Throws<DomainException>(() => order.AddLine(product, 5));
        Assert.Contains("Not enough stock", ex.Message);
        Assert.Equal(2, product.StockQuantity); // nothing reserved
    }

    [Fact]
    public void Cannot_confirm_empty_order()
    {
        var order = new Order("a@b.dk", OrderSource.Api);
        Assert.Throws<DomainException>(order.Confirm);
    }

    [Fact]
    public void Shipped_order_cannot_be_cancelled()
    {
        var order = new Order("a@b.dk", OrderSource.Api);
        order.AddLine(Keyboard(), 1);
        order.Confirm();
        order.Ship();

        Assert.Throws<DomainException>(order.Cancel);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Reserve_rejects_non_positive_quantity(int qty)
    {
        Assert.Throws<DomainException>(() => Keyboard().Reserve(qty, Guid.NewGuid()));
    }

    [Fact]
    public void Every_status_change_is_kept_in_the_history()
    {
        var order = new Order("kunde@test.dk", OrderSource.Api);
        order.AddLine(new Product("SKU-H", "Headset", 100m, 10), 1);

        order.Place();
        order.Confirm();
        order.Cancel();

        Assert.Equal([OrderStatus.Pending, OrderStatus.Confirmed, OrderStatus.Cancelled], order.History.Select(h => h.Status));
    }

    [Fact]
    public void A_rejected_transition_leaves_no_trace_in_the_history()
    {
        var order = new Order("kunde@test.dk", OrderSource.Api);
        order.AddLine(new Product("SKU-H", "Headset", 100m, 10), 1);
        order.Place();

        Assert.Throws<DomainException>(order.Ship); // not confirmed yet

        Assert.Single(order.History);
    }
}
