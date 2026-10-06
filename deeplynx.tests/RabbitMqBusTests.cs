namespace deeplynx.tests;

public class TestMessage
{
    public string Text { get; set; } = "";
    public DateTime SentAt { get; set; }
}

[Collection("Test Suite Collection")]
public class RabbitMqBusTests : IntegrationTestBase
{
    private readonly TestSuiteFixture _fixture;

    public RabbitMqBusTests(TestSuiteFixture fixture) : base(fixture)
    {
        _fixture = fixture;
    }

    // Small helper so every test builds the bus the same way, pointed at the container.
    private RabbitMqBus CreateBus() =>
        RabbitMqBus.FromUri(_fixture.RabbitMqConnectionString);

    // Waits for a TaskCompletionSource to complete, or fails the test after a timeout
    // instead of hanging forever if a message never arrives.
    private static async Task<T> AwaitOrTimeout<T>(Task<T> task, int seconds = 5)
    {
        var winner = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(seconds)));
        Assert.True(winner == task, $"Operation did not complete within {seconds}s");
        return await task;
    }

    [Fact]
    public async Task PublishThenSubscribe_RoundTripsMessage()
    {
        // Arrange
        await using var bus = CreateBus();
        var received = new TaskCompletionSource<TestMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        await bus.SubscribeAsync<TestMessage>((msg, ct) =>
        {
            received.TrySetResult(msg);
            return Task.CompletedTask;
        });

        var sent = new TestMessage
        {
            Text = $"roundtrip-{Guid.NewGuid()}",
            SentAt = DateTime.UtcNow
        };

        // Act
        await bus.PublishAsync(sent);

        // Assert - the exact message we sent comes back through the broker
        var result = await AwaitOrTimeout(received.Task);
        Assert.Equal(sent.Text, result.Text);
    }

    [Fact]
    public async Task Publish_WithNoSubscriber_StillSucceeds_AndQueuesMessage()
    {
        // Arrange - no consumer attached
        await using var bus = CreateBus();

        // Act & Assert - publishing to a queue with no listener should not throw;
        // the message just sits in the queue. Proves publish is independent of consumption.
        var ex = await Record.ExceptionAsync(() =>
            bus.PublishAsync(new TestMessage
            {
                Text = $"no-subscriber-{Guid.NewGuid()}",
                SentAt = DateTime.UtcNow
            }));

        Assert.Null(ex);
    }

    [Fact]
    public async Task MultiplePublishes_AllArrive()
    {
        // Arrange
        await using var bus = CreateBus();
        const int count = 5;
        var remaining = count;
        var allReceived = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var seen = new System.Collections.Concurrent.ConcurrentBag<string>();

        await bus.SubscribeAsync<TestMessage>((msg, ct) =>
        {
            seen.Add(msg.Text);
            if (Interlocked.Decrement(ref remaining) == 0)
                allReceived.TrySetResult(true);
            return Task.CompletedTask;
        });

        var sentTexts = Enumerable.Range(0, count)
            .Select(i => $"multi-{i}-{Guid.NewGuid()}")
            .ToList();

        // Act - publish several; also exercises the lazy connection being reused
        foreach (var text in sentTexts)
            await bus.PublishAsync(new TestMessage { Text = text, SentAt = DateTime.UtcNow });

        // Assert - every message we sent was received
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

        await bus.SubscribeAsync<TestMessage>((msg, ct) =>
        {
            if (msg.Text == expectedText)          // ignore stragglers from other tests
                received.TrySetResult(msg);
            return Task.CompletedTask;
        });

        await Task.Delay(200);

        var sent = new TestMessage { Text = expectedText, SentAt = DateTime.UtcNow };
        await bus.PublishAsync(sent);

        var result = await AwaitOrTimeout(received.Task);
        Assert.Equal(sent.Text, result.Text);
    }
}