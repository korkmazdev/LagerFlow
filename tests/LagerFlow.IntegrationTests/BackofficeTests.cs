using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LagerFlow.Application.Dashboard;
using LagerFlow.Application.Integration;
using LagerFlow.Application.Orders;
using LagerFlow.Application.Products;
using Microsoft.Extensions.DependencyInjection;

namespace LagerFlow.IntegrationTests;

[Collection(nameof(ApiCollection))]
public class BackofficeTests(ApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static async Task<ProductDto> CreateProductAsync(HttpClient admin, int stock)
    {
        var sku = $"B-{Guid.NewGuid().ToString("N")[..8]}";
        var res = await admin.PostAsJsonAsync("/api/products", new CreateProductRequest(sku, "Backoffice test", 50m, stock));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<ProductDto>())!;
    }

    private static object OrderOf(string sku, int qty) => new { lines = new[] { new { sku, quantity = qty } } };

    [Fact]
    public async Task Stock_history_records_who_did_what()
    {
        var admin = await factory.CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, stock: 10);
        var (user, email) = await factory.CreateUserClientAsync();

        var order = (await (await user.PostAsJsonAsync("/api/orders", OrderOf(product.Sku, 3)))
            .Content.ReadFromJsonAsync<OrderDto>(Json))!;
        (await admin.PostAsJsonAsync($"/api/products/{product.Id}/restock", new { quantity = 7 })).EnsureSuccessStatusCode();

        var history = (await admin.GetFromJsonAsync<List<StockMovementDto>>($"/api/products/{product.Id}/movements"))!;

        // newest first
        Assert.Equal(["Restock", "OrderReserved", "Initial"], history.Select(h => h.Reason));
        Assert.Equal([7, -3, 10], history.Select(h => h.Change));
        Assert.Equal(14, history[0].StockAfter);
        Assert.Equal(email, history[1].CreatedBy);
        Assert.Equal(order.Id, history[1].OrderId);
        Assert.Equal(ApiFactory.AdminEmail, history[0].CreatedBy);
    }

    [Fact]
    public async Task Order_history_shows_who_moved_it_and_when_but_only_to_staff()
    {
        var admin = await factory.CreateAdminClientAsync();
        var sku = $"H-{Guid.NewGuid().ToString("N")[..8]}";
        (await admin.PostAsJsonAsync("/api/products",
            new CreateProductRequest(sku, "History test", 50m, 5, Location: "A-01-1"))).EnsureSuccessStatusCode();
        var (user, email) = await factory.CreateUserClientAsync();

        var order = (await (await user.PostAsJsonAsync("/api/orders", OrderOf(sku, 1)))
            .Content.ReadFromJsonAsync<OrderDto>(Json))!;
        (await admin.PostAsync($"/api/orders/{order.Id}/confirm", null)).EnsureSuccessStatusCode();
        (await admin.PostAsync($"/api/orders/{order.Id}/ship", null)).EnsureSuccessStatusCode();

        var staffView = (await admin.GetFromJsonAsync<OrderDto>($"/api/orders/{order.Id}", Json))!;
        Assert.Equal(["Pending", "Confirmed", "Shipped"], staffView.History!.Select(h => h.Status));
        Assert.Equal([email, ApiFactory.AdminEmail, ApiFactory.AdminEmail], staffView.History!.Select(h => h.ChangedBy));
        Assert.Equal("A-01-1", staffView.Lines.Single().Location);

        // the customer sees the same steps, but not which employee did them, nor where it sits in the warehouse
        var customerView = (await user.GetFromJsonAsync<OrderDto>($"/api/orders/{order.Id}", Json))!;
        Assert.Equal(3, customerView.History!.Count);
        Assert.All(customerView.History!, h => Assert.Null(h.ChangedBy));
        Assert.All(customerView.Lines, l => Assert.Null(l.Location));
    }

    [Fact]
    public async Task Normal_users_cannot_see_stock_history_or_dashboard()
    {
        var admin = await factory.CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, stock: 1);
        var (user, _) = await factory.CreateUserClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync($"/api/products/{product.Id}/movements")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/integration/failed-imports")).StatusCode);
    }

    [Fact]
    public async Task Order_stats_only_count_the_users_own_orders()
    {
        var admin = await factory.CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, stock: 10);
        var (user, _) = await factory.CreateUserClientAsync();

        await user.PostAsJsonAsync("/api/orders", OrderOf(product.Sku, 1));
        var second = (await (await user.PostAsJsonAsync("/api/orders", OrderOf(product.Sku, 1)))
            .Content.ReadFromJsonAsync<OrderDto>(Json))!;
        await user.PostAsync($"/api/orders/{second.Id}/cancel", null);

        var mine = (await user.GetFromJsonAsync<OrderStatsDto>("/api/orders/stats"))!;
        var all = (await admin.GetFromJsonAsync<OrderStatsDto>("/api/orders/stats"))!;

        Assert.Equal(new OrderStatsDto(2, 1, 0, 0, 1), mine);
        Assert.True(all.Total >= mine.Total);
    }

    [Fact]
    public async Task Dashboard_returns_seven_days_and_low_stock()
    {
        var admin = await factory.CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, stock: 2);

        var dash = (await admin.GetFromJsonAsync<DashboardDto>("/api/dashboard", Json))!;

        Assert.Equal(7, dash.Last7Days.Count);
        Assert.Contains(dash.LowStock, p => p.Id == product.Id);
    }

    [Fact]
    public async Task Failed_erp_import_can_be_retried_after_restocking()
    {
        var admin = await factory.CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, stock: 1);
        var externalId = $"ERP-T{Guid.NewGuid().ToString("N")[..6]}";

        // simulate what the worker does when an order is rejected
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<FailedImportService>().RecordAsync(
                externalId,
                new CreateOrderRequest("erp-kunde@example.dk", [new OrderLineRequest(product.Sku, 3)]),
                "Not enough stock", CancellationToken.None);
        }

        var failure = (await admin.GetFromJsonAsync<List<FailedImportDto>>("/api/integration/failed-imports", Json))!
            .Single(f => f.ExternalId == externalId);

        // still not enough stock -> stays open, attempt counted
        var first = await (await admin.PostAsync($"/api/integration/failed-imports/{failure.Id}/retry", null))
            .Content.ReadFromJsonAsync<RetryResult>(Json);
        Assert.False(first!.Imported);

        (await admin.PostAsJsonAsync($"/api/products/{product.Id}/restock", new { quantity = 5 })).EnsureSuccessStatusCode();

        var second = await (await admin.PostAsync($"/api/integration/failed-imports/{failure.Id}/retry", null))
            .Content.ReadFromJsonAsync<RetryResult>(Json);
        Assert.True(second!.Imported);
        Assert.Equal(externalId, second.Order!.ExternalId);

        var open = (await admin.GetFromJsonAsync<List<FailedImportDto>>("/api/integration/failed-imports", Json))!;
        Assert.DoesNotContain(open, f => f.Id == failure.Id);

        // resolved -> can't be retried again
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.PostAsync($"/api/integration/failed-imports/{failure.Id}/retry", null)).StatusCode);
    }

    [Fact]
    public async Task Cached_dashboard_is_invalidated_when_an_order_is_placed()
    {
        var admin = await factory.CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, stock: 50);

        // first read fills the cache
        var before = await admin.GetFromJsonAsync<DashboardDto>("/api/dashboard", Json);
        var cached = await admin.GetFromJsonAsync<DashboardDto>("/api/dashboard", Json);
        Assert.Equal(before!.Orders.Total, cached!.Orders.Total);

        var (user, _) = await factory.CreateUserClientAsync();
        (await user.PostAsJsonAsync("/api/orders", OrderOf(product.Sku, 1))).EnsureSuccessStatusCode();

        // without invalidation this would still be the cached number for up to 5 minutes
        var after = await admin.GetFromJsonAsync<DashboardDto>("/api/dashboard", Json);
        Assert.True(after!.Orders.Total > before.Orders.Total);
    }

    private static async Task<ProductDto> CreateAtAsync(HttpClient admin, string location, int stock = 50)
    {
        var sku = $"P-{Guid.NewGuid().ToString("N")[..8]}";
        var res = await admin.PostAsJsonAsync("/api/products",
            new CreateProductRequest(sku, "Pick test", 10m, stock, "cables", location, 5));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<ProductDto>())!;
    }

    [Fact]
    public async Task Pick_list_sums_confirmed_orders_and_sorts_by_location()
    {
        var admin = await factory.CreateAdminClientAsync();
        var shelfZ = await CreateAtAsync(admin, "Z-09-2");
        var shelfY = await CreateAtAsync(admin, "Y-01-1");
        var (user, _) = await factory.CreateUserClientAsync();

        // two orders for the same product + one for the other, all confirmed
        var ids = new List<Guid>();
        foreach (var (sku, qty) in new[] { (shelfZ.Sku, 2), (shelfZ.Sku, 3), (shelfY.Sku, 1) })
        {
            var order = await (await user.PostAsJsonAsync("/api/orders", OrderOf(sku, qty))).Content.ReadFromJsonAsync<OrderDto>(Json);
            ids.Add(order!.Id);
        }
        (await admin.PostAsJsonAsync("/api/orders/confirm", new { ids })).EnsureSuccessStatusCode();

        var pickList = await admin.GetFromJsonAsync<PickList>("/api/orders/pick-list", Json);
        var ours = pickList!.Lines.Where(l => l.Sku == shelfZ.Sku || l.Sku == shelfY.Sku).ToList();

        Assert.Equal([shelfY.Sku, shelfZ.Sku], ours.Select(l => l.Sku)); // Y-01-1 before Z-09-2
        Assert.Equal(5, ours[1].Quantity);  // 2 + 3 summed
        Assert.Equal(2, ours[1].OrderCount);
    }

    [Fact]
    public async Task Batch_confirm_reports_failures_per_order_without_stopping()
    {
        var admin = await factory.CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, stock: 20);
        var (user, _) = await factory.CreateUserClientAsync();
        var ok = await (await user.PostAsJsonAsync("/api/orders", OrderOf(product.Sku, 1))).Content.ReadFromJsonAsync<OrderDto>(Json);
        var cancelled = await (await user.PostAsJsonAsync("/api/orders", OrderOf(product.Sku, 1))).Content.ReadFromJsonAsync<OrderDto>(Json);
        await user.PostAsync($"/api/orders/{cancelled!.Id}/cancel", null);

        var results = await (await admin.PostAsJsonAsync("/api/orders/confirm", new { ids = new[] { cancelled.Id, ok!.Id } }))
            .Content.ReadFromJsonAsync<List<OrderService.BatchResult>>(Json);

        Assert.False(results!.Single(r => r.Id == cancelled.Id).Succeeded);
        Assert.True(results!.Single(r => r.Id == ok.Id).Succeeded);
    }

    [Fact]
    public async Task Orders_can_be_searched_by_customer_or_order_number()
    {
        var admin = await factory.CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, stock: 10);
        var (user, email) = await factory.CreateUserClientAsync();
        var order = await (await user.PostAsJsonAsync("/api/orders", OrderOf(product.Sku, 1))).Content.ReadFromJsonAsync<OrderDto>(Json);

        var byEmail = await admin.GetFromJsonAsync<PagedResultDto>($"/api/orders?search={email[..12]}", Json);
        var byNumber = await admin.GetFromJsonAsync<PagedResultDto>($"/api/orders?search=%23{order!.Id.ToString()[..8]}", Json);

        Assert.Contains(byEmail!.Items, o => o.Id == order.Id);
        Assert.Contains(byNumber!.Items, o => o.Id == order.Id);
    }

    private sealed record PagedResultDto(List<OrderDto> Items);

    [Fact]
    public async Task Invalid_location_is_rejected()
    {
        var admin = await factory.CreateAdminClientAsync();
        var res = await admin.PostAsJsonAsync("/api/products",
            new CreateProductRequest($"L-{Guid.NewGuid().ToString("N")[..6]}", "Bad", 1m, 1, "cables", "shelf 4"));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }
}
