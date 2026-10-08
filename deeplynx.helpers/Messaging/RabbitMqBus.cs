using System.Text.Json;
using deeplynx.interfaces.messaging;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace deeplynx.helpers.messaging;

/// <summary>
/// RabbitMQ implementation of <see cref="IMessagePublisher"/> and <see cref="IMessageSubscriber"/>.
/// </summary>
/// <remarks>
/// Messages are carried as JSON and routed by the stable name from <see cref="MessageTypeAttribute"/>,
/// never by the CLR type name.
/// <para>
/// Publishing and consuming use separate channels. An <see cref="IChannel"/> is not safe for concurrent
/// use, and a channel-level error raised by a consumer would otherwise also break publishing.
/// </para>
/// <para>
/// Includes inline retry logic for transient faults (3 attempts with exponential backoff).
/// </para>
/// </remarks>
public sealed class RabbitMqBus : IMessagePublisher, IMessageSubscriber, IAsyncDisposable
{
    /// <summary>Value of <see cref="MessageBusException.Transport"/> for faults from this adapter.</summary>
    public const string TransportName = "rabbitmq";

    /// <summary>Unacked messages allowed per consumer, so one consumer cannot claim the whole queue.</summary>
    private const ushort PrefetchCount = 20;

    private readonly IConnectionFactory _factory;
    private readonly ILogger<RabbitMqBus> _logger;
    private readonly SemaphoreSlim _connectionLock = new(1, 1);

    private IConnection? _connection;
    private IChannel? _publishChannel;
    private bool _disposed;

    public RabbitMqBus(IConnectionFactory factory, ILogger<RabbitMqBus> logger)
    {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // Let the client recover dropped connections on its own; GetConnectionAsync additionally
        // rebuilds anything that is closed by the time it is needed.
        if (_factory is ConnectionFactory concrete)
        {
            concrete.AutomaticRecoveryEnabled = true;
            concrete.TopologyRecoveryEnabled = true;
        }
    }

    public static RabbitMqBus FromHost(string hostName, ILogger<RabbitMqBus> logger)
        => new(new ConnectionFactory { HostName = hostName }, logger);

    public static RabbitMqBus FromUri(string uri, ILogger<RabbitMqBus> logger)
        => new(new ConnectionFactory { Uri = new Uri(uri) }, logger);

    // ── Publish ──────────────────────────────────────────────────────────────────

    public async Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class
    {
        ArgumentNullException.ThrowIfNull(message);
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Resolved before the try so a missing [MessageType] surfaces as InvalidOperationException
        // (a programming error) rather than being classified as a transport fault.
        var queue = MessageTypeName.For<T>();

        // Direct JSON serialization - no envelope wrapper (matches Insight's pattern)
        var body = JsonSerializer.SerializeToUtf8Bytes(message);

        const int maxAttempts = 3;
        const int baseDelayMs = 200;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                var channel = await GetPublishChannelAsync(ct);
                await DeclareQueueAsync(channel, queue, ct);

                var properties = new BasicProperties
                {
                    // The queue is durable, but without this the message itself is not and would be
                    // lost on a broker restart.
                    Persistent = true,
                    ContentType = "application/json",
                    Type = queue,
                    // Set MessageId for debugging/logging (not exposed to handlers)
                    MessageId = Guid.NewGuid().ToString()
                };

                // Publisher confirmations are enabled on the channel, so this await does not complete
                // until the broker has accepted the message; a rejection surfaces as an exception.
                await channel.BasicPublishAsync(
                    exchange: string.Empty,
                    routingKey: queue,
                    mandatory: true,
                    basicProperties: properties,
                    body: body,
                    cancellationToken: ct);

                // Success - exit retry loop
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var classified = ex is MessageBusException mbe ? mbe : Classify(ex, $"Failed to publish message of type '{queue}'.");

                // Only retry transient faults
                if (!classified.IsTransient || attempt == maxAttempts)
                {
                    throw classified;
                }

                // Exponential backoff with jitter
                var delayMs = baseDelayMs * (1 << (attempt - 1)); // 200ms, 400ms, 800ms
                var jitter = Random.Shared.Next(0, delayMs / 4); // Up to 25% jitter
                var totalDelay = TimeSpan.FromMilliseconds(delayMs + jitter);

                _logger.LogWarning(classified,
                    "Transient fault publishing to {Queue} on attempt {Attempt}/{MaxAttempts}; retrying in {Delay}ms",
                    queue, attempt, maxAttempts, totalDelay.TotalMilliseconds);

                await Task.Delay(totalDelay, ct);
            }
        }
    }

    // ── Subscribe ────────────────────────────────────────────────────────────────

    public async Task<IAsyncDisposable> SubscribeAsync<T>(
        Func<T, CancellationToken, Task> handler,
        CancellationToken ct = default) where T : class
    {
        ArgumentNullException.ThrowIfNull(handler);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var queue = MessageTypeName.For<T>();

        IChannel channel;
        string consumerTag;
        try
        {
            var connection = await GetConnectionAsync(ct);

            // A dedicated channel per subscription: consumer errors stay isolated from publishing
            // and from other subscriptions.
            channel = await connection.CreateChannelAsync(cancellationToken: ct);
            await DeclareQueueAsync(channel, queue, ct);
            await channel.BasicQosAsync(0, PrefetchCount, global: false, ct);

            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += (_, ea) => OnReceivedAsync(channel, queue, handler, ea, ct);

            consumerTag = await channel.BasicConsumeAsync(
                queue, autoAck: false, consumer: consumer, cancellationToken: ct);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or MessageBusException))
        {
            throw Classify(ex, $"Failed to subscribe to messages of type '{queue}'.");
        }

        _logger.LogInformation("Subscribed to {MessageType} with consumer tag {ConsumerTag}", queue, consumerTag);
        return new Subscription(channel, consumerTag, _logger);
    }

    /// <summary>
    /// Handles one delivery. Handler success = ack, handler throws = nack/retry.
    /// </summary>
    /// <remarks>
    /// Every path through this method must ack or nack exactly once. A delivery that is neither stays
    /// unacked until the channel closes and is then redelivered forever — so the handler call is wrapped
    /// and an unexpected throw is still resolved.
    /// </remarks>
    private async Task OnReceivedAsync<T>(
        IChannel channel,
        string queue,
        Func<T, CancellationToken, Task> handler,
        BasicDeliverEventArgs ea,
        CancellationToken ct) where T : class
    {
        T message;
        try
        {
            // Direct JSON deserialization - no envelope (matches Insight's pattern)
            message = JsonSerializer.Deserialize<T>(ea.Body.Span)
                ?? throw new JsonException("Message deserialized to null.");
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or FormatException)
        {
            // A payload that cannot be decoded will never decode. Retry indefinitely until manually removed.
            var messageId = ea.BasicProperties.MessageId ?? "unknown";
            _logger.LogError(ex,
                "Failed to decode message {MessageId} on {Queue}; will retry indefinitely", messageId, queue);
            await SafeNackAsync(channel, ea.DeliveryTag, requeue: true, queue);
            return;
        }

        try
        {
            await handler(message, ct);
            // Success - ack the message
            await SafeAckAsync(channel, ea.DeliveryTag, queue);
        }
        catch (Exception ex)
        {
            // Handler threw - retry indefinitely
            var messageId = ea.BasicProperties.MessageId ?? "unknown";
            _logger.LogWarning(ex,
                "Handler threw for message {MessageId} on {Queue}; retrying", messageId, queue);
            await SafeNackAsync(channel, ea.DeliveryTag, requeue: true, queue);
        }
    }


    // Acks must not throw into the consumer callback; a closed channel means the broker will
    // redeliver anyway, which is correct under at-least-once delivery.
    private async Task SafeAckAsync(IChannel channel, ulong deliveryTag, string queue)
    {
        try
        {
            await channel.BasicAckAsync(deliveryTag, multiple: false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to ack delivery {DeliveryTag} on {Queue}", deliveryTag, queue);
        }
    }

    private async Task SafeNackAsync(IChannel channel, ulong deliveryTag, bool requeue, string queue)
    {
        try
        {
            await channel.BasicNackAsync(deliveryTag, multiple: false, requeue: requeue);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to nack delivery {DeliveryTag} on {Queue}", deliveryTag, queue);
        }
    }

    // ── Connection and topology ──────────────────────────────────────────────────

    /// <summary>
    /// Gets or creates the shared connection. Trusts AutomaticRecoveryEnabled for reconnection.
    /// </summary>
    private async Task<IConnection> GetConnectionAsync(CancellationToken ct)
    {
        if (_connection != null) return _connection;

        await _connectionLock.WaitAsync(ct);
        try
        {
            if (_connection != null) return _connection;
            _connection = await _factory.CreateConnectionAsync(ct);
            return _connection;
        }
        finally { _connectionLock.Release(); }
    }

    /// <summary>
    /// Gets or creates the shared publish channel with confirmations enabled.
    /// </summary>
    private async Task<IChannel> GetPublishChannelAsync(CancellationToken ct)
    {
        if (_publishChannel != null) return _publishChannel;

        var connection = await GetConnectionAsync(ct);

        await _connectionLock.WaitAsync(ct);
        try
        {
            if (_publishChannel != null) return _publishChannel;

            // Publisher confirmations make BasicPublishAsync await broker acceptance, so a rejected
            // publish throws instead of silently vanishing.
            _publishChannel = await connection.CreateChannelAsync(
                new CreateChannelOptions(
                    publisherConfirmationsEnabled: true,
                    publisherConfirmationTrackingEnabled: true),
                cancellationToken: ct);

            return _publishChannel;
        }
        finally { _connectionLock.Release(); }
    }

    /// <summary>
    /// Declares the queue and its dead-letter queue. Idempotent, so it is safe to repeat per operation.
    /// </summary>
    /// <summary>
    /// Declares a simple durable queue with no dead-letter routing.
    /// </summary>
    private static async Task DeclareQueueAsync(IChannel channel, string queue, CancellationToken ct)
    {
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false,
            arguments: null, cancellationToken: ct);
    }

    // ── Fault classification ─────────────────────────────────────────────────────

    /// <summary>
    /// Maps a RabbitMQ client exception onto the shared <see cref="MessageFaultKind"/> vocabulary.
    /// </summary>
    /// <remarks>
    /// This mapping is what lets callers and inline retry logic handle failures
    /// without referencing RabbitMQ types. Messages are kept client-safe: no host names or credentials.
    /// </remarks>
    private static MessageBusException Classify(Exception ex, string message)
    {
        var kind = ex switch
        {
            // Auth/permission failures - permanent
            AuthenticationFailureException => MessageFaultKind.Permanent,
            PossibleAuthenticationFailureException => MessageFaultKind.Permanent,
            OperationInterruptedException oie
                when oie.ShutdownReason?.ReplyCode is 403 or 530 => MessageFaultKind.Permanent,

            // Rejected payloads - never retry
            PublishReturnException => MessageFaultKind.Rejected,
            PublishException => MessageFaultKind.Rejected,
            WireFormattingException => MessageFaultKind.Rejected,
            JsonException => MessageFaultKind.Rejected,

            // Transient connectivity/timeout - retry
            BrokerUnreachableException => MessageFaultKind.Transient,
            ConnectFailureException => MessageFaultKind.Transient,
            TimeoutException => MessageFaultKind.Transient,
            AlreadyClosedException => MessageFaultKind.Transient,
            OperationInterruptedException => MessageFaultKind.Transient,
            ChannelAllocationException => MessageFaultKind.Transient,

            // Unrecognized - permanent (don't retry blindly)
            _ => MessageFaultKind.Permanent
        };

        return new MessageBusException(kind, TransportName, message, ex);
    }

    // ── Lifetime ─────────────────────────────────────────────────────────────────

    /// <summary>Stops one subscription without affecting the rest of the bus.</summary>
    private sealed class Subscription(IChannel channel, string consumerTag, ILogger logger) : IAsyncDisposable
    {
        private bool _disposed;

        public async ValueTask DisposeAsync()
        {
            if (_disposed) return;
            _disposed = true;

            try
            {
                if (channel.IsOpen)
                    await channel.BasicCancelAsync(consumerTag);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to cancel consumer {ConsumerTag}", consumerTag);
            }
            finally
            {
                await DisposeQuietlyAsync(channel);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        await DisposeQuietlyAsync(_publishChannel);
        await DisposeQuietlyAsync(_connection);
        _publishChannel = null;
        _connection = null;
        _connectionLock.Dispose();
    }

    private static async ValueTask DisposeQuietlyAsync(IAsyncDisposable? resource)
    {
        if (resource is null) return;
        try { await resource.DisposeAsync(); }
        catch { /* teardown of an already-faulted connection must not mask the original error */ }
    }
}
