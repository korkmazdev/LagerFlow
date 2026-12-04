using LagerFlow.Domain.Common;

namespace LagerFlow.Domain.Orders;

// Events carry the data a consumer needs, so it doesn't have to call back into the API
// (and get a newer state than the one the event describes).

public record OrderPlaced(Guid OrderId, string CustomerEmail, decimal Total, string Source) : IDomainEvent
{
    public static string EventType => "order.placed";
}

public record OrderConfirmed(Guid OrderId, string CustomerEmail) : IDomainEvent
{
    public static string EventType => "order.confirmed";
}

public record OrderShipped(Guid OrderId, string CustomerEmail) : IDomainEvent
{
    public static string EventType => "order.shipped";
}

public record OrderCancelled(Guid OrderId, string CustomerEmail) : IDomainEvent
{
    public static string EventType => "order.cancelled";
}
