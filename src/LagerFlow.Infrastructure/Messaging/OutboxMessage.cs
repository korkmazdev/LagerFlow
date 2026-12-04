namespace LagerFlow.Infrastructure.Messaging;

/// <summary>
/// Transactional outbox. Events are written to this table in the SAME transaction as the
/// change that caused them, and a background publisher sends them to RabbitMQ afterwards.
///
/// Why not publish straight from the request? Because "save to SQL" and "publish to RabbitMQ"
/// can't be one atomic operation: if the broker is down after the commit the event is lost,
/// and if we publish first and the commit fails we announced something that never happened.
/// With the outbox the worst case is a duplicate, which the consumers handle (idempotency).
/// </summary>
public class OutboxMessage
{
    public Guid Id { get; private set; } = Guid.NewGuid(); // also the RabbitMQ MessageId
    public string Type { get; private set; } = null!;
    public string Payload { get; private set; } = null!;
    public DateTime OccurredAtUtc { get; private set; }
    public DateTime? ProcessedAtUtc { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    /// <summary>W3C traceparent of the request that raised the event, so the trace continues in the consumer.</summary>
    public string? TraceParent { get; private set; }

    private OutboxMessage() { } // EF

    public OutboxMessage(string type, string payload, DateTime occurredAtUtc, string? traceParent)
    {
        Type = type;
        Payload = payload;
        OccurredAtUtc = occurredAtUtc;
        TraceParent = traceParent;
    }

    public void MarkProcessed(DateTime nowUtc) => ProcessedAtUtc = nowUtc;

    public void MarkFailed(string error)
    {
        Attempts++;
        LastError = error.Length > 1000 ? error[..1000] : error;
    }
}

/// <summary>Inbox side: which messages a consumer already handled, so redelivery is a no-op.</summary>
public class ProcessedMessage
{
    public Guid MessageId { get; private set; }
    public string Consumer { get; private set; } = null!;
    public DateTime ProcessedAtUtc { get; private set; }

    private ProcessedMessage() { } // EF

    public ProcessedMessage(Guid messageId, string consumer, DateTime processedAtUtc)
    {
        MessageId = messageId;
        Consumer = consumer;
        ProcessedAtUtc = processedAtUtc;
    }
}
