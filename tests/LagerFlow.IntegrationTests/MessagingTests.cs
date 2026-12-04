using System.Net.Http.Json;
using System.Text.Json;
using LagerFlow.Application.Notifications;
using LagerFlow.Application.Orders;
using LagerFlow.Application.Products;
using LagerFlow.Infrastructure.Messaging;
using LagerFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Testcontainers.RabbitMq;

namespace LagerFlow.IntegrationTests;

[Collection(nameof(ApiCollection))]
public class MessagingTests(ApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task<(OrderDto Order, ProductDto Product)> PlaceOrderAsync(int stock = 12, int quantity = 4)
    {
        var admin = await factory.CreateAdminClientAsync();
        var sku = $"M-{Guid.NewGuid().ToString("N")[..8]}";
        var product = await (await admin.PostAsJsonAsync("/api/products", new CreateProductRequest(sku, "Messaging test", 50m, stock)))
            .Content.ReadFromJsonAsync<ProductDto>();

        var (user, _) = await factory.CreateUserClientAsync();
        var response = await user.PostAsJsonAsync("/api/orders", new { lines = new[] { new { sku, quantity } } });
        response.EnsureSuccessStatusCode();
        return ((await response.Content.ReadFromJsonAsync<OrderDto>(Json))!, product!);
    }

    private async Task<T> InScopeAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private EventConsumer<NotificationHandler> Consumer(RabbitMqConnection? rabbit = null) => new(
        factory.Services.GetRequiredService<IServiceScopeFactory>(), rabbit!, TimeProvider.System,
        NullLogger<EventConsumer<NotificationHandler>>.Instance);

    [Fact]
    public async Task Placing_an_order_writes_events_to_the_outbox_in_the_same_transaction()
    {
        // 12 -> 8 crosses the low stock threshold (10), so we expect two events
        var (order, product) = await PlaceOrderAsync(stock: 12, quantity: 4);

        var messages = await InScopeAsync(db => db.OutboxMessages.AsNoTracking()
            .Where(m => m.Payload.Contains(order.Id.ToString()) || m.Payload.Contains(product.Sku))
            .ToListAsync());

        Assert.Contains(messages, m => m.Type == "order.placed");
        Assert.Contains(messages, m => m.Type == "stock.low");
        Assert.All(messages, m => Assert.Null(m.ProcessedAtUtc)); // the API never talks to RabbitMQ itself
    }

    [Fact]
    public async Task Redelivered_message_is_only_handled_once()
    {
        var (order, _) = await PlaceOrderAsync();
        var messageId = Guid.NewGuid();
        var payload = JsonSerializer.SerializeToElement(new { orderId = order.Id, customerEmail = order.CustomerEmail }, Json);

        Assert.True(await Consumer().HandleOnceAsync(messageId, "order.shipped", payload, default));
        Assert.False(await Consumer().HandleOnceAsync(messageId, "order.shipped", payload, default)); // duplicate

        var count = await InScopeAsync(db => db.Notifications.CountAsync(n => n.OrderId == order.Id && n.EventType == "order.shipped"));
        Assert.Equal(1, count);
    }

    /// <summary>The whole pipeline with a real broker: outbox -> RabbitMQ -> consumer -> notification.</summary>
    [Fact]
    public async Task Events_flow_from_the_outbox_through_RabbitMQ_to_the_consumer()
    {
        await using var broker = new RabbitMqBuilder("rabbitmq:4-alpine").WithUsername("test").WithPassword("test").Build();
        await broker.StartAsync();

        var options = Options.Create(new RabbitMqOptions
        {
            HostName = broker.Hostname, Port = broker.GetMappedPublicPort(5672), UserName = "test", Password = "test"
        });
        await using var rabbit = new RabbitMqConnection(options, NullLogger<RabbitMqConnection>.Instance);

        // start the consumer first so its queue exists before anything is published
        var consumer = Consumer(rabbit);
        await consumer.StartAsync(default);
        await Task.Delay(1500);

        var (order, _) = await PlaceOrderAsync();
        var publisher = new OutboxPublisher(factory.Services.GetRequiredService<IServiceScopeFactory>(), rabbit,
            TimeProvider.System, NullLogger<OutboxPublisher>.Instance);
        while (await publisher.PublishBatchAsync(default) > 0) { }

        // eventual consistency: poll for the consumer's result instead of sleeping a fixed time
        var deadline = DateTime.UtcNow.AddSeconds(15);
        bool handled;
        do
        {
            handled = await InScopeAsync(db => db.Notifications.AnyAsync(n => n.OrderId == order.Id && n.EventType == "order.placed"));
            if (!handled) await Task.Delay(250);
        } while (!handled && DateTime.UtcNow < deadline);

        await consumer.StopAsync(default);
        Assert.True(handled, "the consumer never produced a notification for the order");
    }
}
