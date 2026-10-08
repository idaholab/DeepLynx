namespace deeplynx.interfaces.messaging;

/// <summary>
/// Transport-independent fault classification.
/// </summary>
public enum MessageFaultKind
{
    /// <summary>Network issues, timeouts. Retry with backoff.</summary>
    Transient,

    /// <summary>Invalid payload. Never retry.</summary>
    Rejected,

    /// <summary>Auth failure, config error. Don't retry.</summary>
    Permanent
}

/// <summary>
/// Thrown when a message bus operation fails.
/// </summary>
public class MessageBusException : Exception
{
    public MessageFaultKind Kind { get; }
    public string Transport { get; }
    public bool IsTransient => Kind == MessageFaultKind.Transient;

    public MessageBusException(
        MessageFaultKind kind,
        string transport,
        string message,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
        Transport = transport;
    }
}
