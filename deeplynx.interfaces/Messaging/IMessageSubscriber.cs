namespace deeplynx.interfaces.messaging;

/// <summary>
/// Subscribes to messages from a message bus.
/// </summary>
public interface IMessageSubscriber
{
    /// <summary>
    /// Subscribes to messages. Handler success = ACK, handler throws = NACK and retry.
    /// Returns a disposable that stops the subscription.
    /// </summary>
    Task<IAsyncDisposable> SubscribeAsync<T>(
        Func<T, CancellationToken, Task> handler,
        CancellationToken ct = default) where T : class;
}
