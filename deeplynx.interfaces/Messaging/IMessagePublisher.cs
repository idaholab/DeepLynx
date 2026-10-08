namespace deeplynx.interfaces.messaging;

/// <summary>
/// Publishes messages onto a message bus. Implemented by every transport.
/// </summary>
/// <remarks>
/// This is deliberately separate from <see cref="IMessageSubscriber"/>. Not every transport can consume:
/// AWS EventBridge routes events to configured targets and offers no consumer API, so its adapter
/// implements only this interface rather than throwing <see cref="NotSupportedException"/> from a
/// subscribe method it cannot honor.
/// <para>
/// Failures are reported by throwing <see cref="MessageBusException"/>, whose
/// <see cref="MessageBusException.Kind"/> is normalized across transports. Implementations must not
/// swallow a publish failure or return normally when the broker rejected the message.
/// </para>
/// </remarks>
public interface IMessagePublisher
{
    /// <summary>
    /// Publishes <paramref name="message"/> to the destination registered for <typeparamref name="T"/>.
    /// </summary>
    /// <typeparam name="T">
    /// The message type. Must carry <see cref="MessageTypeAttribute"/>, which supplies the stable
    /// routing name.
    /// </typeparam>
    /// <exception cref="MessageBusException">The message could not be published.</exception>
    /// <exception cref="InvalidOperationException">
    /// <typeparamref name="T"/> is not decorated with <see cref="MessageTypeAttribute"/>.
    /// </exception>
    Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class;
}
