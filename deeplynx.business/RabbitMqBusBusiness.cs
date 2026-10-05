using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using deeplynx.interfaces;

namespace deeplynx.business;

public class RabbitMqBusBusiness : IMessageBus, IAsyncDisposable
{
    private readonly IConnection _connection;
    private readonly IChannel _channel;

    private RabbitMqBusBusiness(IConnection connection, IChannel channel)
    {
        _connection = connection;
        _channel = channel;
    }

    public static async Task<RabbitMqBusBusiness> CreateAsync(string hostName = "localhost")
    {
        var factory = new ConnectionFactory { HostName = hostName };
        var connection = await factory.CreateConnectionAsync();
        var channel = await connection.CreateChannelAsync();
        return new RabbitMqBusBusiness(connection, channel);
    }

    public async Task PublishAsync<T>(T message, CancellationToken ct = default)
        where T : class
    {
        var queue = typeof(T).Name;

        await _channel.QueueDeclareAsync(
            queue: queue, durable: true, exclusive: false,
            autoDelete: false, arguments: null, cancellationToken: ct);

        var body = JsonSerializer.SerializeToUtf8Bytes(message);

        await _channel.BasicPublishAsync(
            exchange: "", routingKey: queue, body: body, cancellationToken: ct);
    }

    public async Task SubscribeAsync<T>(
        Func<T, CancellationToken, Task> handler, CancellationToken ct = default)
        where T : class
    {
        var queue = typeof(T).Name;

        await _channel.QueueDeclareAsync(
            queue: queue, durable: true, exclusive: false,
            autoDelete: false, arguments: null, cancellationToken: ct);

        var consumer = new AsyncEventingBasicConsumer(_channel);

        consumer.ReceivedAsync += async (sender, ea) =>
        {
            var message = JsonSerializer.Deserialize<T>(ea.Body.Span);
            if (message is not null)
                await handler(message, ct);

            await _channel.BasicAckAsync(ea.DeliveryTag, multiple: false, ct);
        };

        await _channel.BasicConsumeAsync(
            queue: queue, autoAck: false, consumer: consumer, cancellationToken: ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _channel.DisposeAsync();
        await _connection.DisposeAsync();
    }
}