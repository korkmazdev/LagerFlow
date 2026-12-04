using System.Diagnostics;
using System.Text;
using LagerFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using RabbitMQ.Client;

namespace LagerFlow.Infrastructure.Messaging;

/// <summary>
/// Moves events from the outbox table to RabbitMQ. Runs in the worker.
/// Delivery is at-least-once: if we crash after publishing but before marking the row,
/// the event goes out again - consumers dedupe on MessageId.
/// </summary>
public class OutboxPublisher(
    IServiceScopeFactory scopes, RabbitMqConnection rabbit, TimeProvider clock, ILogger<OutboxPublisher> log)
    : BackgroundService
{
    private const int BatchSize = 50;
    private const int MaxAttempts = 10;
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var published = await PublishBatchAsync(stoppingToken);
                if (published < BatchSize) await Task.Delay(IdleDelay, clock, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // broker or db down: back off, the rows stay in the outbox and nothing is lost
                log.LogWarning(ex, "Outbox publish failed, retrying in 10 s");
                await Task.Delay(TimeSpan.FromSeconds(10), clock, stoppingToken);
            }
        }
    }

    public async Task<int> PublishBatchAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Retrying execution strategy + manual transaction must be wrapped like this in EF Core.
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            // UPDLOCK + READPAST: rows are locked for this transaction and skipped by others,
            // so two worker instances can run side by side without sending an event twice.
            List<OutboxMessage> batch;
            // The poll runs every 2 s and is almost always empty - tracing it would bury the
            // interesting traces under thousands of one-span "SELECT OutboxMessages" traces.
            using (SuppressInstrumentationScope.Begin())
            {
                batch = await db.OutboxMessages
                    .FromSql($"""
                        SELECT TOP ({BatchSize}) * FROM OutboxMessages WITH (UPDLOCK, ROWLOCK, READPAST)
                        WHERE ProcessedAtUtc IS NULL AND Attempts < {MaxAttempts}
                        ORDER BY OccurredAtUtc
                        """)
                    .ToListAsync(ct);
            }
            if (batch.Count == 0) return 0;

            // one span for the batch (covers the UPDATE at the end); each message's publish span
            // below hangs off the request that raised it instead, so the business trace stays whole
            using var batchActivity = MessagingTelemetry.Source.StartActivity("outbox publish batch", ActivityKind.Internal,
                parentContext: default, links: batch.Select(m => new ActivityLink(MessagingTelemetry.ParentFrom(m.TraceParent))));
            batchActivity?.SetTag("lagerflow.outbox.batch_size", batch.Count);

            var connection = await rabbit.GetAsync(ct);
            // publisher confirms: BasicPublishAsync only returns once the broker has the message
            await using var channel = await connection.CreateChannelAsync(
                new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
            await rabbit.DeclareExchangeAsync(channel, ct);

            foreach (var message in batch)
            {
                using var activity = MessagingTelemetry.Source.StartActivity(
                    $"{message.Type} publish", ActivityKind.Producer, MessagingTelemetry.ParentFrom(message.TraceParent));
                activity?.SetTag("messaging.system", "rabbitmq");
                activity?.SetTag("messaging.destination.name", rabbit.Options.Exchange);
                activity?.SetTag("messaging.message.id", message.Id);

                try
                {
                    var props = new BasicProperties
                    {
                        MessageId = message.Id.ToString(),
                        Type = message.Type,
                        ContentType = "application/json",
                        DeliveryMode = DeliveryModes.Persistent, // survive a broker restart
                        Timestamp = new AmqpTimestamp(new DateTimeOffset(message.OccurredAtUtc).ToUnixTimeSeconds()),
                        Headers = new Dictionary<string, object?> { ["traceparent"] = activity?.Id ?? message.TraceParent }
                    };
                    await channel.BasicPublishAsync(rabbit.Options.Exchange, message.Type, mandatory: false,
                        props, Encoding.UTF8.GetBytes(message.Payload), ct);

                    var now = clock.GetUtcNow().UtcDateTime;
                    message.MarkProcessed(now);
                    MessagingTelemetry.Published.Add(1, new KeyValuePair<string, object?>("type", message.Type));
                    MessagingTelemetry.OutboxLag.Record((now - message.OccurredAtUtc).TotalMilliseconds);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    message.MarkFailed(ex.Message);
                    activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
                    MessagingTelemetry.PublishFailures.Add(1);
                    log.LogWarning(ex, "Could not publish outbox message {Id} ({Type})", message.Id, message.Type);
                }
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return batch.Count;
        });
    }
}
