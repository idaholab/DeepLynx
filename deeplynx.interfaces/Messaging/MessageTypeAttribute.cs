using System.Collections.Concurrent;
using System.Reflection;

namespace deeplynx.interfaces.messaging;

/// <summary>
/// Declares the stable, transport-independent routing name for a message type.
/// </summary>
/// <remarks>
/// Routing must not depend on the CLR type name. An unqualified type name collides across namespaces,
/// and renaming or moving the class would silently change the queue or event type — messages would go
/// somewhere new while existing consumers kept listening to the old name, with no build error.
/// <para>
/// Use a namespaced, versionable name, for example <c>"nexus.record.created"</c>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// [MessageType("nexus.record.created")]
/// public sealed record RecordCreated(long RecordId);
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class MessageTypeAttribute : Attribute
{
    public string Name { get; }

    public MessageTypeAttribute(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Message type name must not be empty.", nameof(name));

        Name = name;
    }
}

/// <summary>
/// Resolves the stable routing name for a message type from its <see cref="MessageTypeAttribute"/>.
/// </summary>
public static class MessageTypeName
{
    private static readonly ConcurrentDictionary<Type, string> Cache = new();

    /// <summary>
    /// Returns the routing name declared by <typeparamref name="T"/>'s <see cref="MessageTypeAttribute"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// <typeparamref name="T"/> has no <see cref="MessageTypeAttribute"/>. This fails on the first
    /// publish or subscribe rather than defaulting to a name that could route messages to the wrong
    /// destination.
    /// </exception>
    public static string For<T>() => For(typeof(T));

    /// <inheritdoc cref="For{T}"/>
    public static string For(Type messageType)
    {
        ArgumentNullException.ThrowIfNull(messageType);

        return Cache.GetOrAdd(messageType, static type =>
            type.GetCustomAttribute<MessageTypeAttribute>()?.Name
            ?? throw new InvalidOperationException(
                $"Message type '{type.FullName}' is missing [MessageType]. Add it with a stable "
                + "name such as \"nexus.record.created\" so routing does not depend on the CLR type name."));
    }
}
