using RabbitMQ.Client;
using deeplynx.helpers.messaging;
using deeplynx.interfaces;
using deeplynx.models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace deeplynx.tests.Messaging;

public class TestMessage
{
    public string Text { get; set; } = "";
    public DateTime SentAt { get; set; }
}

// ────────────────────────────────────────────────────────────────
//  Behavior tests — construct the bus directly, no env vars, no DI.
//
//  All tests share a single durable queue named after the message
//  type (typeof(TestMessage).Name == "TestMessage"), so the queue is
//  purged before AND after every test. Without this, a test like
//  Publish_WithNoSubscriber_StillSucceeds leaves a message in the
//  durable queue that a later subscribing test would wrongly receive.
// ────────────────────────────────────────────────────────────────
[Collection("Test Suite Collection")]
public class RabbitMqBusTests : IntegrationTestBase, IAsyncLifetime
{
    private const string QueueName = nameof(TestMessage);
    private const string EmbeddingQueueName = nameof(EmbeddingCompletedEvent);

    private readonly TestSuiteFixture _fixture;

    public RabbitMqBusTests(TestSuiteFixture fixture) : base(fixture)
    {
        _fixture = fixture;
    }

    // Runs before each test in this class.
    public async Task InitializeAsync() => await PurgeQueueAsync();

    // Runs after each test in this class — leaves the broker clean for the next.
    public async Task DisposeAsync() => await PurgeQueueAsync();

    private RabbitMqBus CreateBus()
        => RabbitMqBus.FromUri(_fixture.RabbitMqConnectionString);

    // Declares (idempotently) and purges the shared queue so each test
    // starts from an empty, known state.
    private async Task PurgeQueueAsync()
    {
        var factory = new ConnectionFactory
        {
            Uri = new Uri(_fixture.RabbitMqConnectionString)
        };

        await using var conn = await factory.CreateConnectionAsync();
        await using var ch = await conn.CreateChannelAsync();

        // Must match the declaration the bus uses, or QueueDeclare throws.
        foreach (var queue in new[] { QueueName, EmbeddingQueueName })
        {
            await ch.QueueDeclareAsync(queue, durable: true, exclusive: false,
                autoDelete: false, arguments: null);
            await ch.QueuePurgeAsync(queue);
        }
    }

    private static async Task<T> AwaitOrTimeout<T>(Task<T> task, int seconds = 5)
    {
        var winner = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(seconds)));
        Assert.True(winner == task, $"Operation did not complete within {seconds}s");
        return await task;
    }

    [Fact]
    public async Task PublishThenSubscribe_RoundTripsMessage()
    {
        await using var bus = CreateBus();
        var received = new TaskCompletionSource<TestMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        await using var subscription = await bus.SubscribeAsync<TestMessage>((message, ct) =>
        {
            received.TrySetResult(message);
            return Task.CompletedTask;
        });

        var sent = new TestMessage
        {
            Text = $"roundtrip-{Guid.NewGuid()}",
            SentAt = DateTime.UtcNow
        };

        await bus.PublishAsync(sent);

        var result = await AwaitOrTimeout(received.Task);
        Assert.Equal(sent.Text, result.Text);
    }

    [Fact]
    public async Task Publish_WithNoSubscriber_StillSucceeds_AndQueuesMessage()
    {
        await using var bus = CreateBus();

        var ex = await Record.ExceptionAsync(() =>
            bus.PublishAsync(new TestMessage
            {
                Text = $"no-subscriber-{Guid.NewGuid()}",
                SentAt = DateTime.UtcNow
            }));

        Assert.Null(ex);
        // The message intentionally remains queued; DisposeAsync purges it
        // so it can't leak into the next test.
    }

    [Fact]
    public async Task MultiplePublishes_AllArrive()
    {
        await using var bus = CreateBus();
        const int count = 5;
        var remaining = count;
        var allReceived = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var seen = new System.Collections.Concurrent.ConcurrentBag<string>();

        await using var subscription = await bus.SubscribeAsync<TestMessage>((message, ct) =>
        {
            seen.Add(message.Text);
            if (Interlocked.Decrement(ref remaining) == 0)
                allReceived.TrySetResult(true);
            return Task.CompletedTask;
        });

        var sentTexts = Enumerable.Range(0, count)
            .Select(i => $"multi-{i}-{Guid.NewGuid()}")
            .ToList();

        foreach (var text in sentTexts)
            await bus.PublishAsync(new TestMessage { Text = text, SentAt = DateTime.UtcNow });

        await AwaitOrTimeout(allReceived.Task, seconds: 10);
        foreach (var text in sentTexts)
            Assert.Contains(text, seen);
    }

    [Fact]
    public async Task Subscribe_ReceivesMessagePublishedAfterSubscribing()
    {
        await using var bus = CreateBus();

        var expectedText = $"live-{Guid.NewGuid()}";
        var received = new TaskCompletionSource<TestMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        await using var subscription = await bus.SubscribeAsync<TestMessage>((message, ct) =>
        {
            if (message.Text == expectedText)
                received.TrySetResult(message);
            return Task.CompletedTask;
        });

        await Task.Delay(200);

        var sent = new TestMessage { Text = expectedText, SentAt = DateTime.UtcNow };
        await bus.PublishAsync(sent);

        var result = await AwaitOrTimeout(received.Task);
        Assert.Equal(sent.Text, result.Text);
    }

    // ────────────────────────────────────────────────────────────────
    //  EmbeddingCompletedSubscriber — real RabbitMqBus + real subscriber,
    //  with IInsightBusiness mocked so no database is involved.
    // ────────────────────────────────────────────────────────────────

    private static EmbeddingCompletedEvent CreateEmbeddingEvent() => new()
    {
        OrganizationId = 11,
        ProjectId = 22,
        RecordId = 33,
        JobId = $"job-{Guid.NewGuid()}"
    };

    // Builds a subscriber whose scoped IInsightBusiness is the supplied mock.
    // onScopeResolved fires each time a scope resolves the business, i.e. once per message.
    private static (EmbeddingCompletedSubscriber Subscriber, ServiceProvider Provider) CreateEmbeddingSubscriber(
        RabbitMqBus bus, Mock<IInsightBusiness> business, Action? onScopeResolved = null)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ =>
        {
            onScopeResolved?.Invoke();
            return business.Object;
        });

        var provider = services.BuildServiceProvider();
        var subscriber = new EmbeddingCompletedSubscriber(
            bus,
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<EmbeddingCompletedSubscriber>.Instance);

        return (subscriber, provider);
    }

    [Fact]
    public async Task EmbeddingSubscriber_DeliversEventToBusinessLayer()
    {
        await using var bus = CreateBus();
        var received = new TaskCompletionSource<EmbeddingCompletedEvent>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var business = new Mock<IInsightBusiness>();
        business
            .Setup(b => b.HandleEmbeddingCompleted(It.IsAny<EmbeddingCompletedEvent>(), It.IsAny<CancellationToken>()))
            .Callback<EmbeddingCompletedEvent, CancellationToken>((evt, _) => received.TrySetResult(evt))
            .Returns(Task.CompletedTask);

        var (subscriber, provider) = CreateEmbeddingSubscriber(bus, business);
        await using var _ = provider;
        await subscriber.StartAsync(CancellationToken.None);

        var sent = CreateEmbeddingEvent();
        await bus.PublishAsync(sent);

        var result = await AwaitOrTimeout(received.Task);
        await subscriber.StopAsync(CancellationToken.None);

        Assert.Equal(sent.OrganizationId, result.OrganizationId);
        Assert.Equal(sent.ProjectId, result.ProjectId);
        Assert.Equal(sent.RecordId, result.RecordId);
        Assert.Equal(sent.JobId, result.JobId);
    }

    [Fact]
    public async Task EmbeddingSubscriber_ResolvesNewScopePerMessage()
    {
        await using var bus = CreateBus();
        const int count = 3;
        var remaining = count;
        var scopesResolved = 0;
        var allHandled = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var business = new Mock<IInsightBusiness>();
        business
            .Setup(b => b.HandleEmbeddingCompleted(It.IsAny<EmbeddingCompletedEvent>(), It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                if (Interlocked.Decrement(ref remaining) == 0)
                    allHandled.TrySetResult(true);
            })
            .Returns(Task.CompletedTask);

        var (subscriber, provider) = CreateEmbeddingSubscriber(
            bus, business, onScopeResolved: () => Interlocked.Increment(ref scopesResolved));
        await using var _ = provider;
        await subscriber.StartAsync(CancellationToken.None);

        for (var i = 0; i < count; i++)
            await bus.PublishAsync(CreateEmbeddingEvent());

        await AwaitOrTimeout(allHandled.Task, seconds: 10);
        await subscriber.StopAsync(CancellationToken.None);

        Assert.Equal(count, scopesResolved);
    }

    [Fact]
    public async Task EmbeddingSubscriber_HandlerThrows_MessageIsRedelivered()
    {
        await using var bus = CreateBus();
        var attempts = 0;
        var secondAttempt = new TaskCompletionSource<EmbeddingCompletedEvent>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var business = new Mock<IInsightBusiness>();
        business
            .Setup(b => b.HandleEmbeddingCompleted(It.IsAny<EmbeddingCompletedEvent>(), It.IsAny<CancellationToken>()))
            .Returns((EmbeddingCompletedEvent evt, CancellationToken _) =>
            {
                if (Interlocked.Increment(ref attempts) == 1)
                    throw new InvalidOperationException("Simulated failure");

                secondAttempt.TrySetResult(evt);
                return Task.CompletedTask;
            });

        var (subscriber, provider) = CreateEmbeddingSubscriber(bus, business);
        await using var _ = provider;
        await subscriber.StartAsync(CancellationToken.None);

        var sent = CreateEmbeddingEvent();
        await bus.PublishAsync(sent);

        var redelivered = await AwaitOrTimeout(secondAttempt.Task, seconds: 10);
        await subscriber.StopAsync(CancellationToken.None);

        Assert.Equal(sent.JobId, redelivered.JobId);
        Assert.True(attempts >= 2, "Message should be requeued after the handler throws");
    }

    [Fact]
    public async Task EmbeddingSubscriber_StopAsync_StopsReceivingMessages()
    {
        await using var bus = CreateBus();
        var handled = 0;
        var firstHandled = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var business = new Mock<IInsightBusiness>();
        business
            .Setup(b => b.HandleEmbeddingCompleted(It.IsAny<EmbeddingCompletedEvent>(), It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                Interlocked.Increment(ref handled);
                firstHandled.TrySetResult(true);
            })
            .Returns(Task.CompletedTask);

        var (subscriber, provider) = CreateEmbeddingSubscriber(bus, business);
        await using var _ = provider;
        await subscriber.StartAsync(CancellationToken.None);

        // Confirm the subscription is live before stopping, otherwise the test proves nothing.
        await bus.PublishAsync(CreateEmbeddingEvent());
        await AwaitOrTimeout(firstHandled.Task);

        await subscriber.StopAsync(CancellationToken.None);
        await bus.PublishAsync(CreateEmbeddingEvent());
        await Task.Delay(TimeSpan.FromSeconds(1));

        Assert.Equal(1, handled);
    }
}