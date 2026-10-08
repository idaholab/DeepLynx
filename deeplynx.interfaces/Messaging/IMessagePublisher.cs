namespace deeplynx.interfaces.messaging;

/// <summary>
/// Publishes messages to a message bus.
/// </summary>
public interface IMessagePublisher
{
    /// <summary>
    /// Publishes a message. Message type must have <see cref="MessageTypeAttribute"/>.
    /// </summary>
    Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class;
}
