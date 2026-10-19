using deeplynx.interfaces;
using deeplynx.interfaces.messaging;
using deeplynx.models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace deeplynx.helpers.messaging;

public class EmbeddingCompletedSubscriber : BackgroundService
{
    private static readonly TimeSpan InitialBackoff = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(1);
    private readonly IMessageSubscriber _subscriber;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmbeddingCompletedSubscriber> _logger;

    public EmbeddingCompletedSubscriber(
        IMessageSubscriber subscriber,
        IServiceScopeFactory scopeFactory,
        ILogger<EmbeddingCompletedSubscriber> logger)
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
                // create new subscription using whatever event service is configured
                subscription = await _subscriber.SubscribeAsync<EmbeddingCompletedEvent>(HandleAsync, stoppingToken);
                _logger.LogInformation("Subscribed to {EventType}", nameof(EmbeddingCompletedEvent));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Failed to subscribe to {EventType}; retrying in {BackoffSeconds}s",
                    nameof(EmbeddingCompletedEvent), backoff.TotalSeconds);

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
    private async Task HandleAsync(EmbeddingCompletedEvent evt, CancellationToken ct)
    {
        // The bus is a singleton; resolve scoped services (DbContext, businesses) per message.
        using var scope = _scopeFactory.CreateScope();

        _logger.LogInformation("Embedding completed: record={RecordId} job={JobId}", evt.RecordId, evt.JobId);

        var insightBusiness = scope.ServiceProvider.GetRequiredService<IInsightBusiness>();
        await insightBusiness.HandleEmbeddingCompleted(evt, ct);
    }
}
