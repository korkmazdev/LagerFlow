using System.Text.Json;

namespace LagerFlow.Application.Abstractions;

/// <summary>
/// Business logic for reacting to domain events from the message bus. Delivery, retries,
/// dead-lettering and deduplication are handled by the infrastructure around it.
/// </summary>
public interface IEventHandler
{
    /// <summary>Consumer name, also used for the queue name and the dedupe table.</summary>
    static abstract string Name { get; }

    /// <summary>Topic routing keys to subscribe to, e.g. "order.*".</summary>
    static abstract string[] RoutingKeys { get; }

    /// <summary>Add changes to the DbContext; the caller saves them together with the dedupe record.</summary>
    Task HandleAsync(string eventType, JsonElement payload, CancellationToken ct);
}
