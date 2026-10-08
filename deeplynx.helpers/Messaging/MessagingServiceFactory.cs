using deeplynx.interfaces.messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace deeplynx.helpers.messaging;

/// <summary>
/// Factory for registering message bus implementations based on environment configuration.
/// </summary>
public static class MessagingServiceFactory
{
    /// <summary>Environment variable determining which messaging provider to use (rabbitmq, eventbridge, eventgrid).</summary>
    public const string MessagingProviderVariable = "MESSAGING_PROVIDER";

    /// <summary>Environment variable holding the RabbitMQ host name.</summary>
    public const string RabbitMqHostVariable = "RABBITMQ_HOST";

    /// <summary>Environment variable holding a full RabbitMQ URI, taking precedence over the host name.</summary>
    public const string RabbitMqUriVariable = "RABBITMQ_URI";

    /// <summary>
    /// Registers <see cref="IMessagePublisher"/> and <see cref="IMessageSubscriber"/>.
    /// Subscribes via RabbitMQ always. Publishes via MESSAGING_PROVIDER (rabbitmq, eventbridge, eventgrid).
    /// </summary>
    public static IServiceCollection AddNexusMessaging(this IServiceCollection services)
    {
        var provider = Environment.GetEnvironmentVariable(MessagingProviderVariable)?.ToLower();

        // Always use RabbitMQ for subscribing
        services.AddSingleton<RabbitMqBus>(CreateRabbitMqBus);
        services.AddSingleton<IMessageSubscriber>(sp => sp.GetRequiredService<RabbitMqBus>());

        // Use configured provider for publishing
        switch (provider)
        {
            case "rabbitmq":
            case null:
            case "":
                services.AddSingleton<IMessagePublisher>(sp => sp.GetRequiredService<RabbitMqBus>());
                break;

            case "eventbridge":
                throw new NotImplementedException("EventBridge not yet implemented.");
                // Future: services.AddSingleton<IMessagePublisher, EventBridgeBus>();

            case "eventgrid":
                throw new NotImplementedException("Event Grid not yet implemented.");
                // Future: services.AddSingleton<IMessagePublisher, EventGridBus>();

            default:
                throw new InvalidOperationException(
                    $"Unknown MESSAGING_PROVIDER: '{provider}'. Valid: rabbitmq, eventbridge, eventgrid.");
        }

        return services;
    }

    private static RabbitMqBus CreateRabbitMqBus(IServiceProvider sp)
    {
        var logger = sp.GetRequiredService<ILogger<RabbitMqBus>>();

        var uri = Environment.GetEnvironmentVariable(RabbitMqUriVariable);
        if (!string.IsNullOrWhiteSpace(uri))
            return RabbitMqBus.FromUri(uri, logger);

        var host = Environment.GetEnvironmentVariable(RabbitMqHostVariable);
        if (string.IsNullOrWhiteSpace(host))
            throw new InvalidOperationException(
                $"{RabbitMqHostVariable} or {RabbitMqUriVariable} must be configured for RabbitMQ messaging.");

        return RabbitMqBus.FromHost(host, logger);
    }
}
