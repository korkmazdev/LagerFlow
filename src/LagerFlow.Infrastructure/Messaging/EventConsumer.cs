using System.Diagnostics;
using System.Text;
using System.Text.Json;
using LagerFlow.Application.Abstractions;
using LagerFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace LagerFlow.Infrastructure.Messaging;

/// <summary>
/// Generic RabbitMQ consumer for an <see cref="IEventHandler"/>. Gives every handler the same
/// guarantees, so the handlers themselves stay plain business code:
///  - its own durable queue bound to the event types it wants
///  - idempotency: MessageId is recorded in ProcessedMessages in the same transaction as the handler's changes
///  - a few in-process retries, then the message goes to a dead-letter queue instead of blocking the queue
///  - trace context continued from the "traceparent" header
/// </summary>
public class EventConsumer<THandler>(
    IServiceScopeFactory scopes, RabbitMqConnection rabbit, TimeProvider clock, ILogger<EventConsumer<THandler>> log)
    : BackgroundService
    where THandler : IEventHandler
{
    private const int MaxAttempts = 3;

    private readonly string _queue = $"lagerflow.{THandler.Name}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // the broker may not be up yet when the container starts
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(stoppingToken);
                return;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning(ex, "Consumer {Queue} could not start, retrying in 5 s", _queue);
                await Task.Delay(TimeSpan.FromSeconds(5), clock, stoppingToken);
            }
        }
    }

    private async Task ConsumeAsync(CancellationToken ct)
    {
        var connection = await rabbit.GetAsync(ct);
        var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await rabbit.DeclareExchangeAsync(channel, ct);

        // dead-letter queue: messages that failed MaxAttempts times end up here to be inspected
        var dlq = _queue + ".dlq";
        await channel.QueueDeclareAsync(dlq, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueDeclareAsync(_queue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = "",          // default exchange...
                ["x-dead-letter-routing-key"] = dlq       // ...routes by queue name
            }, cancellationToken: ct);
        foreach (var key in THandler.RoutingKeys)
            await channel.QueueBindAsync(_queue, rabbit.Options.Exchange, key, cancellationToken: ct);

        // at most 10 unacked messages at a time per consumer
        await channel.BasicQosAsync(0, 10, global: false, ct);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) => await OnMessageAsync(channel, ea, ct);
        await channel.BasicConsumeAsync(_queue, autoAck: false, consumer, ct);
        log.LogInformation("Consuming {Queue} ({Keys})", _queue, string.Join(", ", THandler.RoutingKeys));

        await Task.Delay(Timeout.Infinite, ct);
    }

    private async Task OnMessageAsync(IChannel channel, BasicDeliverEventArgs ea, CancellationToken ct)
    {
        var traceParent = ea.BasicProperties.Headers?.TryGetValue("traceparent", out var tp) == true && tp is byte[] bytes
            ? Encoding.UTF8.GetString(bytes)
            : null;
        using var activity = MessagingTelemetry.Source.StartActivity(
            $"{ea.RoutingKey} process", ActivityKind.Consumer, MessagingTelemetry.ParentFrom(traceParent));
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination.name", _queue);
        activity?.SetTag("messaging.message.id", ea.BasicProperties.MessageId);

        if (!Guid.TryParse(ea.BasicProperties.MessageId, out var messageId))
        {
            log.LogError("Message on {Queue} has no valid MessageId, dead-lettering it", _queue);
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, ct);
            return;
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var payload = JsonDocument.Parse(ea.Body);
                await HandleOnceAsync(messageId, ea.RoutingKey, payload.RootElement, ct);
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, ct);
                MessagingTelemetry.Consumed.Add(1, new KeyValuePair<string, object?>("type", ea.RoutingKey));
                return;
            }
            catch (Exception ex) when (attempt < MaxAttempts && !ct.IsCancellationRequested)
            {
                log.LogWarning(ex, "Handling {Type} {Id} failed (attempt {Attempt}), retrying", ea.RoutingKey, messageId, attempt);
                await Task.Delay(TimeSpan.FromMilliseconds(200 * Math.Pow(4, attempt)), clock, ct);
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Giving up on {Type} {Id}, moving it to the dead-letter queue", ea.RoutingKey, messageId);
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
                MessagingTelemetry.DeadLettered.Add(1);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
                return;
            }
        }
    }

    /// <summary>Public so integration tests can drive a handler without a broker.</summary>
    public async Task<bool> HandleOnceAsync(Guid messageId, string type, JsonElement payload, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var handler = scope.ServiceProvider.GetRequiredService<THandler>();

        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            var consumer = THandler.Name; // static abstract members can't be used inside an expression tree
            if (await db.ProcessedMessages.AnyAsync(m => m.MessageId == messageId && m.Consumer == consumer, ct))
            {
                log.LogInformation("Skipping duplicate {Type} {Id}", type, messageId);
                return false;
            }

            await handler.HandleAsync(type, payload, ct);
            db.ProcessedMessages.Add(new ProcessedMessage(messageId, THandler.Name, clock.GetUtcNow().UtcDateTime));

            // the primary key on (MessageId, Consumer) is the real guard if two copies race
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return true;
        });
    }
}
