using Amazon.EventBridge;
using Amazon.SQS;
using deeplynx.interfaces.messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace deeplynx.helpers.messaging;

public static class MessagingServiceFactory
{
    public const string MessagingProviderVariable = "MESSAGING_PROVIDER";
    public const string RabbitMqHostVariable = "RABBITMQ_HOST";
    public const string RabbitMqUriVariable = "RABBITMQ_URI";
    public const string EventBridgeBusNameVariable = "EVENTBRIDGE_BUS_NAME";
    public const string EventBridgeSourceVariable = "EVENTBRIDGE_SOURCE";
    public const string EventBridgeEndpointUrlVariable = "EVENTBRIDGE_ENDPOINT_URL";
    public const string SqsQueueUrlVariable = "SQS_QUEUE_URL";
    public const string SqsEndpointUrlVariable = "SQS_ENDPOINT_URL";

    /// <summary>
    /// True when MESSAGING_PROVIDER names a real provider. False when it is unset, empty or "none".
    /// Use this to avoid registering message consumers (hosted services) that have nothing to listen to.
    /// </summary>
    // public static bool IsMessagingEnabled() =>
    //     Environment.GetEnvironmentVariable(MessagingProviderVariable)?.ToLower() is { Length: > 0 } provider
    //     && provider != "none";

    public static IServiceCollection AddNexusMessaging(this IServiceCollection services)
    {
        var provider = Environment.GetEnvironmentVariable(MessagingProviderVariable)?.ToLower();

        switch (provider)
        {
            // With no configuration no messages will be sent. Warning will be logged. 
            case null:
            case "":
            case "none":
                services.AddSingleton<IMessagePublisher, NoOpMessageBus>();
                services.AddSingleton<IMessageSubscriber, NoOpMessageBus>();
                break;

            case "rabbitmq":
                services.AddSingleton<RabbitMqBus>(CreateRabbitMqBus);
                services.AddSingleton<IMessagePublisher>(sp => sp.GetRequiredService<RabbitMqBus>());
                services.AddSingleton<IMessageSubscriber>(sp => sp.GetRequiredService<RabbitMqBus>());
                // listen for embedding updates using the rabbitMQ IMessageSubscriber implementation
                services.AddHostedService<EmbeddingUpdateSubscriber>();
                break;

            case "eventbridge":
                services.AddSingleton<EventBridgeBus>(CreateEventBridgeBus);
                services.AddSingleton<IMessagePublisher>(sp => sp.GetRequiredService<EventBridgeBus>());
                services.AddSingleton<IMessageSubscriber>(sp => sp.GetRequiredService<EventBridgeBus>());
                // listen for embedding updates using the eventbridge IMessageSubscriber implementation
                services.AddHostedService<EmbeddingUpdateSubscriber>();
                break;

            default:
                throw new InvalidOperationException(
                    $"Unknown MESSAGING_PROVIDER: '{provider}'. Valid: rabbitmq, none, eventbridge.");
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

    private static EventBridgeBus CreateEventBridgeBus(IServiceProvider sp)
    {
        var busName = Environment.GetEnvironmentVariable(EventBridgeBusNameVariable);
        var source = Environment.GetEnvironmentVariable(EventBridgeSourceVariable);
        var endpointUrl = Environment.GetEnvironmentVariable(EventBridgeEndpointUrlVariable);
        var sqsQueueUrl = Environment.GetEnvironmentVariable(SqsQueueUrlVariable);
        var sqsEndpointUrl = Environment.GetEnvironmentVariable(SqsEndpointUrlVariable);
        var logger = sp.GetRequiredService<ILogger<EventBridgeBus>>();

        AmazonEventBridgeClient eventBridgeClient;
        try
        {
            var config = new Amazon.EventBridge.AmazonEventBridgeConfig();

            // Support for local EventBridge (LocalStack, etc.)
            if (!string.IsNullOrWhiteSpace(endpointUrl))
            {
                logger.LogInformation($"Configuring EventBridge client with endpoint: {endpointUrl}");
                config.ServiceURL = endpointUrl;
                config.AuthenticationRegion = Environment.GetEnvironmentVariable("AWS_REGION") ?? "us-east-1";
            }

            eventBridgeClient = new AmazonEventBridgeClient(config);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to create EventBridge client. For local development with LocalStack, set EVENTBRIDGE_ENDPOINT_URL, AWS_ACCESS_KEY_ID=test, AWS_SECRET_ACCESS_KEY=test. Or set MESSAGING_PROVIDER=none to disable messaging.");
            throw new InvalidOperationException(
                "Failed to create EventBridge client. " +
                "For local development: set EVENTBRIDGE_ENDPOINT_URL (e.g., http://localhost:4566) and dummy AWS credentials. " +
                "For production: ensure AWS credentials are configured. " +
                "Or set MESSAGING_PROVIDER=none to disable messaging.",
                ex);
        }

        // Create SQS client for subscription (optional)
        AmazonSQSClient? sqsClient = null;
        if (!string.IsNullOrWhiteSpace(sqsQueueUrl))
        {
            try
            {
                var sqsConfig = new Amazon.SQS.AmazonSQSConfig();

                // Support for local SQS (LocalStack, etc.)
                if (!string.IsNullOrWhiteSpace(sqsEndpointUrl))
                {
                    logger.LogInformation($"Configuring SQS client with endpoint: {sqsEndpointUrl}");
                    sqsConfig.ServiceURL = sqsEndpointUrl;
                    sqsConfig.AuthenticationRegion = Environment.GetEnvironmentVariable("AWS_REGION") ?? "us-east-1";
                }

                sqsClient = new AmazonSQSClient(sqsConfig);
                logger.LogInformation($"SQS subscriber configured with queue: {sqsQueueUrl}");
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to create SQS client. Subscription will not be available.");
            }
        }

        return new EventBridgeBus(
            eventBridgeClient,
            eventBusName: busName ?? "default",
            source: source ?? "nexus",
            sqsClient: sqsClient,
            queueUrl: sqsQueueUrl);
    }

    /// <summary>
    /// No-op message bus implementation that logs attempts to send messages when no message bus is configured.
    /// </summary>
    private sealed class NoOpMessageBus : IMessagePublisher, IMessageSubscriber
    {
        private readonly ILogger<NoOpMessageBus> _logger;

        public NoOpMessageBus(ILogger<NoOpMessageBus> logger)
        {
            _logger = logger;
        }

        public Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class
        {
            var warning = $"Attempted to publish message of type {typeof(T).Name} but no message bus is configured. " +
                         "Set MESSAGING_PROVIDER environment variable to enable messaging.";

            _logger.LogWarning(warning);
            Console.WriteLine($"WARNING: {warning}");

            return Task.CompletedTask;
        }

        public Task<IAsyncDisposable> SubscribeAsync<T>(
            Func<T, CancellationToken, Task> handler,
            CancellationToken ct = default) where T : class
        {
            var warning = $"Attempted to subscribe to messages of type {typeof(T).Name} but no message bus is configured. " +
                         "Set MESSAGING_PROVIDER environment variable to enable messaging.";

            _logger.LogWarning(warning);
            Console.WriteLine($"WARNING: {warning}");

            return Task.FromResult<IAsyncDisposable>(new NoOpSubscription());
        }

        private sealed class NoOpSubscription : IAsyncDisposable
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
