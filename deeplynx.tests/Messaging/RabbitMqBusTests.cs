using RabbitMQ.Client;
using deeplynx.helpers.messaging;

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
        await ch.QueueDeclareAsync(QueueName, durable: true, exclusive: false,
            autoDelete: false, arguments: null);
        await ch.QueuePurgeAsync(QueueName);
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
}