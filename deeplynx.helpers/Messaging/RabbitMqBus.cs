using System.Text.Json;
using deeplynx.interfaces.messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace deeplynx.helpers.messaging;

public class RabbitMqBus : IMessagePublisher, IMessageSubscriber, IAsyncDisposable
{
    private readonly IConnectionFactory _factory;
    private IConnection? _connection;
    private IChannel? _channel;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public RabbitMqBus(string hostName)
        : this(new ConnectionFactory { HostName = hostName }) { }

    public static RabbitMqBus FromUri(string uri)
        => new(new ConnectionFactory { Uri = new Uri(uri) });

    public RabbitMqBus(IConnectionFactory factory) => _factory = factory;

    private async Task<IChannel> GetChannelAsync(CancellationToken ct)
    {
        if (_channel is not null) return _channel;

        await _lock.WaitAsync(ct);
        try
        {
            if (_channel is not null) return _channel;
            _connection = await _factory.CreateConnectionAsync(ct);
            _channel = await _connection.CreateChannelAsync(cancellationToken: ct);
            return _channel;
        }
        finally { _lock.Release(); }
    }

    public async Task PublishAsync<T>(T message, CancellationToken ct = default)
        where T : class
    {
        var channel = await GetChannelAsync(ct);
        var queue = typeof(T).Name;

        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false,
            autoDelete: false, arguments: null, cancellationToken: ct);

        var body = JsonSerializer.SerializeToUtf8Bytes(message);
        await channel.BasicPublishAsync("", queue, body, cancellationToken: ct);
    }

    public async Task<IAsyncDisposable> SubscribeAsync<T>(
        Func<T, CancellationToken, Task> handler, CancellationToken ct = default)
        where T : class
    {
        var channel = await GetChannelAsync(ct);
        var queue = typeof(T).Name;

        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false,
            autoDelete: false, arguments: null, cancellationToken: ct);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (sender, ea) =>
        {
            try
            {
                var message = JsonSerializer.Deserialize<T>(ea.Body.Span);
                if (message is not null) await handler(message, ct);
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, ct);
            }
            catch
            {
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, ct);
            }
        };

        var consumerTag = await channel.BasicConsumeAsync(queue, autoAck: false, consumer: consumer,
            cancellationToken: ct);

        // Return a disposable handle that represents the active subscription.
        // When disposed, it cancels the consumer and stops receiving messages from RabbitMQ.
        // This allows callers to control subscription lifetime: await subscription.DisposeAsync() to unsubscribe.
        return new Subscription(channel, consumerTag);
    }

    private sealed class Subscription(IChannel channel, string consumerTag) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                if (channel.IsOpen)
                    await channel.BasicCancelAsync(consumerTag);
            }
            catch { /* ignore disposal errors */ }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null) await _channel.DisposeAsync();
        if (_connection is not null) await _connection.DisposeAsync();
    }
}
