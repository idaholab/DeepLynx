using deeplynx.interfaces.messaging;
using Microsoft.Extensions.DependencyInjection;

namespace deeplynx.helpers.messaging;

public static class MessagingServiceFactory
{
    public const string MessagingProviderVariable = "MESSAGING_PROVIDER";
    public const string RabbitMqHostVariable = "RABBITMQ_HOST";
    public const string RabbitMqUriVariable = "RABBITMQ_URI";

    public static IServiceCollection AddNexusMessaging(this IServiceCollection services)
    {
        var provider = Environment.GetEnvironmentVariable(MessagingProviderVariable)?.ToLower();

        switch (provider)
        {
            case "rabbitmq":
            case null:
            case "":
                services.AddSingleton<RabbitMqBus>(CreateRabbitMqBus);
                services.AddSingleton<IMessagePublisher>(sp => sp.GetRequiredService<RabbitMqBus>());
                services.AddSingleton<IMessageSubscriber>(sp => sp.GetRequiredService<RabbitMqBus>());
                break;

            case "eventbridge":
                throw new NotImplementedException("EventBridge not yet implemented.");
                // Future:
                // services.AddSingleton<IMessagePublisher, EventBridgeBus>();
                // services.AddSingleton<IMessageSubscriber, EventBridgeBus>();

            case "eventgrid":
                throw new NotImplementedException("Event Grid not yet implemented.");
                // Future:
                // services.AddSingleton<IMessagePublisher, EventGridBus>();
                // services.AddSingleton<IMessageSubscriber, EventGridBus>();

            default:
                throw new InvalidOperationException(
                    $"Unknown MESSAGING_PROVIDER: '{provider}'. Valid: rabbitmq, eventbridge, eventgrid.");
        }

        return services;
    }

    private static RabbitMqBus CreateRabbitMqBus(IServiceProvider sp)
    {
        var uri = Environment.GetEnvironmentVariable(RabbitMqUriVariable);
        if (!string.IsNullOrWhiteSpace(uri))
            return RabbitMqBus.FromUri(uri);

        var host = Environment.GetEnvironmentVariable(RabbitMqHostVariable);
        if (string.IsNullOrWhiteSpace(host))
            throw new InvalidOperationException(
                $"{RabbitMqHostVariable} or {RabbitMqUriVariable} must be configured for RabbitMQ messaging.");

        return new RabbitMqBus(host);
    }
}
