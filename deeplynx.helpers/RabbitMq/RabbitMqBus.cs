using System.Text.Json;
using deeplynx.interfaces;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

public class RabbitMqBus : IMessageBus, IAsyncDisposable
{
    private readonly IConnectionFactory _factory;
    private readonly string _hostName;
    private IConnection? _connection;
    private IChannel? _channel;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public RabbitMqBus(string hostName)
    : this(new ConnectionFactory { HostName = hostName }) { }

    public static RabbitMqBus FromUri(string uri)
        => new(new ConnectionFactory { Uri = new Uri(uri) });

    // the shared constructor that both paths feed into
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

    public async Task SubscribeAsync<T>(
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
            var message = JsonSerializer.Deserialize<T>(ea.Body.Span);
            if (message is not null) await handler(message, ct);
            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, ct);
        };

        await channel.BasicConsumeAsync(queue, autoAck: false, consumer: consumer,
            cancellationToken: ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null) await _channel.DisposeAsync();
        if (_connection is not null) await _connection.DisposeAsync();
    }
}