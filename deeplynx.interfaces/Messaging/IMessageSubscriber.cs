namespace deeplynx.interfaces.messaging;

/// <summary>
/// Consumes messages from a message bus. Implemented only by transports with a real consumer API
/// (RabbitMQ, and Azure Event Grid namespace topics via pull delivery).
/// </summary>
public interface IMessageSubscriber
{
    /// <summary>
    /// Begins consuming messages of type <typeparamref name="T"/>, invoking <paramref name="handler"/>
    /// for each one.
    /// </summary>
    /// <param name="handler">
    /// Receives the message directly. If the handler completes successfully, the message is acknowledged
    /// and removed from the queue. If the handler throws, the message is requeued for redelivery and will
    /// be retried indefinitely until it succeeds or is manually removed from the queue.
    /// </param>
    /// <returns>
    /// A handle that stops this subscription when disposed, leaving the rest of the bus usable.
    /// </returns>
    /// <exception cref="MessageBusException">The subscription could not be established.</exception>
    /// <exception cref="InvalidOperationException">
    /// <typeparamref name="T"/> is not decorated with <see cref="MessageTypeAttribute"/>.
    /// </exception>
    Task<IAsyncDisposable> SubscribeAsync<T>(
        Func<T, CancellationToken, Task> handler,
        CancellationToken ct = default) where T : class;
}
