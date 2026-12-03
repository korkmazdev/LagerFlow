using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LagerFlow.Application.Common;
using LagerFlow.Application.Orders;
using LagerFlow.Application.Products;

namespace LagerFlow.IntegrationTests;

[Collection(nameof(ApiCollection))]
public class OrderFlowTests(ApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task<ProductDto> CreateProductAsync(HttpClient admin, int stock)
    {
        var sku = $"T-{Guid.NewGuid().ToString("N")[..8]}";
        var response = await admin.PostAsJsonAsync("/api/products", new CreateProductRequest(sku, "Test product", 100m, stock));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProductDto>())!;
    }

    [Fact]
    public async Task Placing_and_cancelling_an_order_updates_stock()
    {
        var admin = await factory.CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, stock: 10);
        var (user, email) = await factory.CreateUserClientAsync();

        var created = await user.PostAsJsonAsync("/api/orders", new { lines = new[] { new { sku = product.Sku, quantity = 4 } } });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var order = (await created.Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal(email, order.CustomerEmail); // taken from the token
        Assert.Equal(400m, order.Total);

        var afterOrder = await admin.GetFromJsonAsync<ProductDto>($"/api/products/{product.Id}");
        Assert.Equal(6, afterOrder!.StockQuantity);

        (await user.PostAsync($"/api/orders/{order.Id}/cancel", null)).EnsureSuccessStatusCode();

        var afterCancel = await admin.GetFromJsonAsync<ProductDto>($"/api/products/{product.Id}");
        Assert.Equal(10, afterCancel!.StockQuantity);
    }

    [Fact]
    public async Task Ordering_more_than_in_stock_returns_400()
    {
        var admin = await factory.CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, stock: 2);
        var (user, _) = await factory.CreateUserClientAsync();

        var response = await user.PostAsJsonAsync("/api/orders", new { lines = new[] { new { sku = product.Sku, quantity = 3 } } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Users_cannot_see_or_cancel_each_others_orders()
    {
        var admin = await factory.CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, stock: 5);
        var (alice, _) = await factory.CreateUserClientAsync();
        var (bob, _) = await factory.CreateUserClientAsync();

        var created = await alice.PostAsJsonAsync("/api/orders", new { lines = new[] { new { sku = product.Sku, quantity = 1 } } });
        var order = (await created.Content.ReadFromJsonAsync<OrderDto>(Json))!;

        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/orders/{order.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"/api/orders/{order.Id}/cancel", null)).StatusCode);

        var bobsList = await bob.GetFromJsonAsync<PagedResult<OrderDto>>("/api/orders", Json);
        Assert.DoesNotContain(bobsList!.Items, o => o.Id == order.Id);
    }

    [Fact]
    public async Task Concurrent_orders_never_oversell()
    {
        var admin = await factory.CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, stock: 3);
        var (user, _) = await factory.CreateUserClientAsync();

        // 10 parallel orders for 1 item each, only 3 in stock
        var tasks = Enumerable.Range(0, 10).Select(_ =>
            user.PostAsJsonAsync("/api/orders", new { lines = new[] { new { sku = product.Sku, quantity = 1 } } }));
        var results = await Task.WhenAll(tasks);

        var stock = (await admin.GetFromJsonAsync<ProductDto>($"/api/products/{product.Id}"))!.StockQuantity;
        var succeeded = results.Count(r => r.StatusCode == HttpStatusCode.Created);

        Assert.True(succeeded <= 3, $"{succeeded} orders succeeded with only 3 in stock");
        Assert.Equal(3 - succeeded, stock);
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created),
            r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.BadRequest }));
    }

    [Fact]
    public async Task OData_filter_on_products_works()
    {
        var admin = await factory.CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, stock: 1);

        var json = await admin.GetStringAsync($"/odata/Products?$filter=Sku eq '{product.Sku}'&$select=Sku,StockQuantity");

        Assert.Contains(product.Sku, json);
        Assert.DoesNotContain("\"Price\"", json); // $select respected
    }
}
