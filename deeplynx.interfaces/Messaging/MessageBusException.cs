namespace deeplynx.interfaces.messaging;

/// <summary>
/// Transport-independent classification of a message bus failure.
/// </summary>
/// <remarks>
/// Each adapter maps its SDK's native errors onto these values. That mapping is what makes error
/// handling uniform across RabbitMQ, Event Grid, and EventBridge: callers and the retry logic
/// branch on <see cref="MessageFaultKind"/> and never on a transport-specific exception type.
/// </remarks>
public enum MessageFaultKind
{
    /// <summary>
    /// Transient fault: broker unreachable, rate limited, timeout. Retry with backoff.
    /// </summary>
    Transient,

    /// <summary>
    /// Payload rejected: malformed, too large, or failing a schema check. Retrying the
    /// same payload cannot succeed, so this is never retried.
    /// </summary>
    Rejected,

    /// <summary>
    /// Permanent failure: auth failed, unrecognized error. Not transient — retrying will
    /// fail identically or may trip lockout policies.
    /// </summary>
    Permanent
}

/// <summary>
/// Thrown when a message bus operation fails, carrying a normalized <see cref="MessageFaultKind"/> so
/// callers do not have to know which transport is configured.
/// </summary>
/// <remarks>
/// Publish failures throw rather than returning a result type, matching the codebase convention that
/// business operations throw instead of returning ambiguous failure values. A result type would also
/// let a caller ignore a failed publish by never inspecting it.
/// <para>
/// Keep <see cref="Exception.Message"/> client-safe — no hostnames, connection strings, credentials, or
/// payload contents. It may be surfaced in a ProblemDetails response and is written to logs.
/// </para>
/// </remarks>
public class MessageBusException : Exception
{
    /// <summary>The normalized fault classification.</summary>
    public MessageFaultKind Kind { get; }

    /// <summary>
    /// Which transport produced the fault (for example <c>"rabbitmq"</c>), for logging and metrics.
    /// </summary>
    public string Transport { get; }

    /// <summary>
    /// Whether retrying the identical operation could reasonably succeed. Inline retry logic
    /// branches on this.
    /// </summary>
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
