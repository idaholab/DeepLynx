using deeplynx.interfaces;
using deeplynx.interfaces.messaging;
using deeplynx.models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace deeplynx.helpers.messaging;

/// <summary>
/// Subscribes to <see cref="EmbeddingUpdateEvent"/> on whichever message bus is configured
/// <see cref="MessagingServiceFactory.IsMessagingEnabled"/> is true.
/// </summary>
public class EmbeddingUpdateSubscriber : BackgroundService
{
    private static readonly TimeSpan InitialBackoff = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(1);
    private readonly IMessageSubscriber _subscriber;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmbeddingUpdateSubscriber> _logger;

    public EmbeddingUpdateSubscriber(
        IMessageSubscriber subscriber,
        IServiceScopeFactory scopeFactory,
        ILogger<EmbeddingUpdateSubscriber> logger)
    {
        _subscriber = subscriber;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // An unhandled exception here would stop the host, so a broker that is down at startup
        // must be retried rather than thrown.
        IAsyncDisposable? subscription = null;
        var backoff = InitialBackoff;

        while (subscription is null && !stoppingToken.IsCancellationRequested)
        {
            try
            {
                subscription = await _subscriber.SubscribeAsync<EmbeddingUpdateEvent>(HandleAsync, stoppingToken);
                _logger.LogInformation("Subscribed to {EventType}", nameof(EmbeddingUpdateEvent));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Failed to subscribe to {EventType}; retrying in {BackoffSeconds}s",
                    nameof(EmbeddingUpdateEvent), backoff.TotalSeconds);

                try
                {
                    await Task.Delay(backoff, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                backoff = TimeSpan.FromSeconds(Math.Min(backoff.TotalSeconds * 2, MaxBackoff.TotalSeconds));
            }
        }

        if (subscription is null) return;

        await using (subscription)
        {
            try
            {
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // shutting down
            }
        }
    }

    /// <summary>
    /// Throwing nacks (RabbitMQ) or leaves the message on the queue (SQS), so handlers must be idempotent.
    /// </summary>
    private async Task HandleAsync(EmbeddingUpdateEvent evt, CancellationToken ct)
    {
        // The bus is a singleton; resolve scoped services (DbContext, businesses) per message.
        using var scope = _scopeFactory.CreateScope();

        _logger.LogInformation(
            "Embedding update: record={RecordId} job={JobId} stage={Stage} status={Status} progress={Progress}",
            evt.RecordId, evt.JobId, evt.Stage, evt.Status, evt.Progress);

        if (!string.IsNullOrEmpty(evt.Error))
        {
            _logger.LogWarning("Embedding job {JobId} for record {RecordId} reported error: {Error}",
                evt.JobId, evt.RecordId, evt.Error);
        }

        var insightBusiness = scope.ServiceProvider.GetRequiredService<IInsightBusiness>();
        await insightBusiness.HandleEmbeddingUpdate(evt, ct);
    }
}
