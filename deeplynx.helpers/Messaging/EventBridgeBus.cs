using System.Text.Json;
using Amazon.EventBridge;
using Amazon.EventBridge.Model;
using deeplynx.interfaces.messaging;

namespace deeplynx.helpers.messaging;

/// <summary>
/// AWS EventBridge message bus implementation supporting message publishing.
/// </summary>
public class EventBridgeBus : IMessagePublisher, IAsyncDisposable
{
    private readonly IAmazonEventBridge _client;
    private readonly string _eventBusName;
    private readonly string _source;

    /// <summary>
    /// Creates an EventBridge bus with the specified client and configuration.
    /// </summary>
    /// <param name="client">EventBridge client instance</param>
    /// <param name="eventBusName">Name of the EventBridge bus (default: "default")</param>
    /// <param name="source">Event source identifier (default: "nexus")</param>
    public EventBridgeBus(
        IAmazonEventBridge client,
        string eventBusName = "default",
        string source = "nexus")
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _eventBusName = eventBusName;
        _source = source;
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

    public ValueTask DisposeAsync()
    {
        _client?.Dispose();
        return ValueTask.CompletedTask;
    }
}
