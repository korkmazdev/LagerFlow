namespace LagerFlow.Domain.Notifications;

public enum NotificationKind
{
    CustomerEmail = 0,  // what would be emailed to the customer (simulated - no SMTP in this demo)
    StaffAlert = 1      // e.g. low stock, shown to warehouse staff
}

/// <summary>Produced by the event consumer in the worker - the visible end of the event pipeline.</summary>
public class Notification
{
    public long Id { get; private set; }
    public NotificationKind Kind { get; private set; }
    public string? Recipient { get; private set; }
    public string Title { get; private set; } = null!;
    public string Message { get; private set; } = null!;
    public string EventType { get; private set; } = null!;
    public Guid? OrderId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private Notification() { } // EF

    public Notification(NotificationKind kind, string? recipient, string title, string message,
        string eventType, Guid? orderId, DateTime createdAtUtc)
    {
        Kind = kind;
        Recipient = recipient;
        Title = title;
        Message = message;
        EventType = eventType;
        OrderId = orderId;
        CreatedAtUtc = createdAtUtc;
    }
}
