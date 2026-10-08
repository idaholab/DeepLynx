using System.Collections.Concurrent;
using System.Reflection;

namespace deeplynx.interfaces.messaging;

/// <summary>
/// Declares the stable routing name for a message type. Use namespaced names like "nexus.record.created".
/// </summary>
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
/// Resolves routing names from <see cref="MessageTypeAttribute"/>.
/// </summary>
public static class MessageTypeName
{
    private static readonly ConcurrentDictionary<Type, string> Cache = new();

    public static string For<T>() => For(typeof(T));

    public static string For(Type messageType)
    {
        ArgumentNullException.ThrowIfNull(messageType);

        return Cache.GetOrAdd(messageType, static type =>
            type.GetCustomAttribute<MessageTypeAttribute>()?.Name
            ?? throw new InvalidOperationException(
                $"Message type '{type.FullName}' is missing [MessageType] attribute."));
    }
}
