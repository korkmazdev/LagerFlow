using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace LagerFlow.Infrastructure.Messaging;

public class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    [Required] public string HostName { get; init; } = "localhost";
    public int Port { get; init; } = 5672;
    [Required] public string UserName { get; init; } = null!;
    [Required] public string Password { get; init; } = null!;

    /// <summary>Topic exchange all domain events go to; routing key = event type (e.g. "order.shipped").</summary>
    public string Exchange { get; init; } = "lagerflow.events";
}

/// <summary>
/// One long-lived connection per process (connections are expensive, channels are cheap).
/// Automatic recovery is on, so a broker restart doesn't need an app restart.
/// </summary>
public sealed class RabbitMqConnection(IOptions<RabbitMqOptions> options, ILogger<RabbitMqConnection> log) : IAsyncDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IConnection? _connection;

    public RabbitMqOptions Options => options.Value;

    public async Task<IConnection> GetAsync(CancellationToken ct)
    {
        if (_connection is { IsOpen: true }) return _connection;

        await _lock.WaitAsync(ct);
        try
        {
            if (_connection is { IsOpen: true }) return _connection;

            var o = options.Value;
            var factory = new ConnectionFactory
            {
                HostName = o.HostName,
                Port = o.Port,
                UserName = o.UserName,
                Password = o.Password,
                ClientProvidedName = AppDomain.CurrentDomain.FriendlyName,
                AutomaticRecoveryEnabled = true,
                TopologyRecoveryEnabled = true
            };
            _connection = await factory.CreateConnectionAsync(ct);
            log.LogInformation("Connected to RabbitMQ at {Host}:{Port}", o.HostName, o.Port);
            return _connection;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Declares the exchange. Idempotent, so publisher and consumers can both call it.</summary>
    public async Task DeclareExchangeAsync(IChannel channel, CancellationToken ct) =>
        await channel.ExchangeDeclareAsync(Options.Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
    }
}
