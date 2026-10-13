using System.Text.Json;
using System.Text.Json.Serialization;
using Amazon.EventBridge;
using Amazon.EventBridge.Model;
using Amazon.SQS;
using Amazon.SQS.Model;
using deeplynx.interfaces.messaging;

namespace deeplynx.helpers.messaging;

/// <summary>
/// AWS EventBridge message bus implementation supporting message publishing and SQS-based subscription.
/// </summary>
public class EventBridgeBus : IMessagePublisher, IMessageSubscriber, IAsyncDisposable
{
    private readonly IAmazonEventBridge _client;
    private readonly string _eventBusName;
    private readonly string _source;
    private readonly IAmazonSQS? _sqsClient;
    private readonly string? _queueUrl;
    private readonly Dictionary<Type, object> _activeSubscriptions = new();
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>
    /// Creates an EventBridge bus with the specified client and configuration.
    /// </summary>
    /// <param name="client">EventBridge client instance</param>
    /// <param name="eventBusName">Name of the EventBridge bus (default: "default")</param>
    /// <param name="source">Event source identifier (default: "nexus")</param>
    /// <param name="sqsClient">Optional SQS client for subscribing to messages</param>
    /// <param name="queueUrl">Optional SQS queue URL for subscribing to messages</param>
    public EventBridgeBus(
        IAmazonEventBridge client,
        string eventBusName = "default",
        string source = "nexus",
        IAmazonSQS? sqsClient = null,
        string? queueUrl = null)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _eventBusName = eventBusName;
        _source = source;
        _sqsClient = sqsClient;
        _queueUrl = queueUrl;
    }

    /// <summary>
    /// Publishes a message to EventBridge.
    /// The message type name is used as the DetailType for EventBridge filtering.
    /// </summary>
    public async Task PublishAsync<T>(T message, CancellationToken ct = default)
        where T : class
    {
        if (message == null)
            throw new ArgumentNullException(nameof(message));

        var detailType = typeof(T).Name;
        var detail = JsonSerializer.Serialize(message);

        var request = new PutEventsRequest
        {
            Entries = new List<PutEventsRequestEntry>
            {
                new PutEventsRequestEntry
                {
                    EventBusName = _eventBusName,
                    Source = _source,
                    DetailType = detailType,
                    Detail = detail,
                    Time = DateTime.UtcNow
                }
            }
        };

        var response = await _client.PutEventsAsync(request, ct);

        // Check for failures
        if (response.FailedEntryCount > 0)
        {
            var failedEntry = response.Entries.FirstOrDefault(e => e.ErrorCode != null);
            throw new InvalidOperationException(
                $"Failed to publish event to EventBridge. ErrorCode: {failedEntry?.ErrorCode}, ErrorMessage: {failedEntry?.ErrorMessage}");
        }
    }

    /// <summary>
    /// Subscribes to messages of a specific type from the SQS queue.
    /// Messages are filtered by EventBridge detail-type matching typeof(T).Name.
    /// </summary>
    public async Task<IAsyncDisposable> SubscribeAsync<T>(
        Func<T, CancellationToken, Task> handler,
        CancellationToken ct = default) where T : class
    {
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));

        if (_sqsClient == null || _queueUrl == null)
            throw new InvalidOperationException(
                "SQS client and queue URL must be configured to subscribe to messages. " +
                "Set SQS_QUEUE_URL and SQS_ENDPOINT_URL environment variables.");

        await _lock.WaitAsync(ct);
        try
        {
            var messageType = typeof(T);
            if (_activeSubscriptions.ContainsKey(messageType))
            {
                throw new InvalidOperationException(
                    $"Already subscribed to message type {messageType.Name}");
            }

            var subscription = new Subscription<T>(this, handler, ct);
            _activeSubscriptions[messageType] = subscription;

            return subscription;
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task UnsubscribeAsync(Type messageType)
    {
        await _lock.WaitAsync();
        try
        {
            _activeSubscriptions.Remove(messageType);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Subscription handle that polls SQS for messages and routes them to the handler.
    /// </summary>
    private sealed class Subscription<T> : IAsyncDisposable where T : class
    {
        private readonly EventBridgeBus _parent;
        private readonly Func<T, CancellationToken, Task> _handler;
        private readonly CancellationTokenSource _cts;
        private readonly Task _pollingTask;
        private bool _disposed;

        public Subscription(
            EventBridgeBus parent,
            Func<T, CancellationToken, Task> handler,
            CancellationToken parentCt)
        {
            _parent = parent;
            _handler = handler;
            _cts = CancellationTokenSource.CreateLinkedTokenSource(parentCt);
            _pollingTask = Task.Run(() => PollMessagesAsync(_cts.Token), _cts.Token);
        }

        private async Task PollMessagesAsync(CancellationToken ct)
        {
            var messageType = typeof(T).Name;

            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var request = new ReceiveMessageRequest
                    {
                        QueueUrl = _parent._queueUrl!,
                        MaxNumberOfMessages = 10,
                        WaitTimeSeconds = 20, // Long polling
                        MessageAttributeNames = ["All"],
                        AttributeNames = ["All"]
                    };

                    var response = await _parent._sqsClient!.ReceiveMessageAsync(request, ct);

                    foreach (var sqsMessage in response.Messages)
                    {
                        await ProcessMessageAsync(sqsMessage, ct);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    // Brief backoff before retrying
                    await Task.Delay(TimeSpan.FromSeconds(5), ct);
                }
            }
        }

        private async Task ProcessMessageAsync(Message sqsMessage, CancellationToken ct)
        {
            var messageType = typeof(T).Name;

            try
            {
                // Parse EventBridge envelope
                var envelope = JsonSerializer.Deserialize<EventBridgeEnvelope>(sqsMessage.Body);
                if (envelope == null)
                {
                    await DeleteMessageAsync(sqsMessage.ReceiptHandle, ct);
                    return;
                }

                // Filter by detail-type (should match typeof(T).Name)
                if (envelope.DetailType != messageType)
                {
                    // Wrong message type for this subscription, ignore but delete
                    await DeleteMessageAsync(sqsMessage.ReceiptHandle, ct);
                    return;
                }

                // Deserialize the detail field as the actual message
                var message = JsonSerializer.Deserialize<T>(envelope.Detail);
                if (message == null)
                {
                    await DeleteMessageAsync(sqsMessage.ReceiptHandle, ct);
                    return;
                }

                // Invoke handler
                await _handler(message, ct);

                // Success: delete message from queue
                await DeleteMessageAsync(sqsMessage.ReceiptHandle, ct);
            }
            catch
            {
                // Do NOT delete message - it will become visible again after visibility timeout
            }
        }

        private async Task DeleteMessageAsync(string receiptHandle, CancellationToken ct)
        {
            try
            {
                await _parent._sqsClient!.DeleteMessageAsync(
                    _parent._queueUrl!,
                    receiptHandle,
                    ct);
            }
            catch
            {
                // Non-fatal: message might be reprocessed
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed) return;
            _disposed = true;

            try
            {
                _cts.Cancel();
                await _pollingTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected during cancellation
            }
            finally
            {
                _cts.Dispose();
                await _parent.UnsubscribeAsync(typeof(T));
            }
        }
    }

    /// <summary>
    /// EventBridge event envelope structure.
    /// See: https://docs.aws.amazon.com/eventbridge/latest/userguide/eb-events.html
    /// </summary>
    private class EventBridgeEnvelope
    {
        [JsonPropertyName("version")]
        public string Version { get; set; } = "";

        [JsonPropertyName("id")]
        public string Id { get; set; } = "";

        [JsonPropertyName("detail-type")]
        public string DetailType { get; set; } = "";

        [JsonPropertyName("source")]
        public string Source { get; set; } = "";

        [JsonPropertyName("time")]
        public string Time { get; set; } = "";

        [JsonPropertyName("region")]
        public string Region { get; set; } = "";

        [JsonPropertyName("resources")]
        public List<string> Resources { get; set; } = [];

        [JsonPropertyName("detail")]
        public JsonElement Detail { get; set; }
    }

    public async ValueTask DisposeAsync()
    {
        await _lock.WaitAsync();
        try
        {
            // Dispose all active subscriptions
            foreach (var subscription in _activeSubscriptions.Values.OfType<IAsyncDisposable>())
            {
                await subscription.DisposeAsync();
            }
            _activeSubscriptions.Clear();
        }
        finally
        {
            _lock.Release();
        }

        _client?.Dispose();
        _sqsClient?.Dispose();
    }
}
