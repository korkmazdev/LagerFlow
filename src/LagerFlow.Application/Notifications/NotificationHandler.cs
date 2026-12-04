using System.Text.Json;
using LagerFlow.Application.Abstractions;
using LagerFlow.Domain.Notifications;
using LagerFlow.Domain.Orders;
using LagerFlow.Domain.Products;

namespace LagerFlow.Application.Notifications;

public record NotificationDto(
    long Id, string Kind, string? Recipient, string Title, string Message, string EventType, Guid? OrderId, DateTime CreatedAtUtc);

/// <summary>
/// Turns order and stock events into customer emails (simulated) and staff alerts.
/// Runs in the worker, decoupled from the API: a slow or broken mail provider can't
/// make "ship order" fail or slow down.
/// </summary>
public class NotificationHandler(IAppDbContext db, TimeProvider clock) : IEventHandler
{
    public static string Name => "notifications";
    public static string[] RoutingKeys => ["order.*", "stock.low"];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task HandleAsync(string eventType, JsonElement payload, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var notification = eventType switch
        {
            "order.placed" => Customer(payload.Deserialize<OrderPlaced>(Json)!, e =>
                ("Tak for din ordre", $"Vi har modtaget din ordre på {e.Total:N2} kr. og giver besked, når den er bekræftet."), e => e.OrderId, e => e.CustomerEmail),
            "order.confirmed" => Customer(payload.Deserialize<OrderConfirmed>(Json)!, _ =>
                ("Din ordre er bekræftet", "Vi pakker den nu."), e => e.OrderId, e => e.CustomerEmail),
            "order.shipped" => Customer(payload.Deserialize<OrderShipped>(Json)!, _ =>
                ("Din ordre er afsendt", "Pakken er på vej."), e => e.OrderId, e => e.CustomerEmail),
            "order.cancelled" => Customer(payload.Deserialize<OrderCancelled>(Json)!, _ =>
                ("Din ordre er annulleret", "Kontakt os, hvis det er en fejl."), e => e.OrderId, e => e.CustomerEmail),
            "stock.low" => StockAlert(payload.Deserialize<StockLow>(Json)!),
            _ => null // a new event type we don't care about (yet) is not an error
        };

        if (notification is not null) db.Notifications.Add(notification);
        return Task.CompletedTask;

        Notification Customer<T>(T e, Func<T, (string Title, string Message)> text, Func<T, Guid> orderId, Func<T, string> email)
        {
            var (title, message) = text(e);
            return new Notification(NotificationKind.CustomerEmail, email(e), title, message, eventType, orderId(e), now);
        }

        Notification StockAlert(StockLow e) => new(NotificationKind.StaffAlert, null,
            $"Lav beholdning: {e.Sku}", $"{e.Name} har kun {e.StockQuantity} stk. tilbage.", eventType, null, now);
    }
}
