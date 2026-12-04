namespace LagerFlow.Domain.Common;

/// <summary>Something that happened in the domain that other parts of the system may care about.</summary>
public interface IDomainEvent
{
    /// <summary>Stable name used as the message type / routing key, e.g. "order.shipped".</summary>
    static abstract string EventType { get; }
}

/// <summary>
/// Entities record events while they change; the DbContext collects them on save and
/// writes them to the outbox in the same transaction (see AppDbContext).
/// </summary>
public abstract class AggregateRoot
{
    private readonly List<object> _events = [];

    public IReadOnlyCollection<object> DomainEvents => _events;

    protected void Raise<T>(T e) where T : IDomainEvent => _events.Add(e);

    public void ClearDomainEvents() => _events.Clear();
}
