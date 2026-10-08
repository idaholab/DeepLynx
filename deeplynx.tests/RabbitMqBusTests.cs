using deeplynx.helpers.messaging;
using deeplynx.interfaces.messaging;
using Microsoft.Extensions.Logging.Abstractions;

namespace deeplynx.tests;

[MessageType("nexus.test.message")]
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

    private RabbitMqBus CreateBus() =>
        RabbitMqBus.FromUri(_fixture.RabbitMqConnectionString, NullLogger<RabbitMqBus>.Instance);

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

    [Fact]
    public async Task Publish_WithInvalidConnectionString_ThrowsTransientException()
    {
        var invalidBus = RabbitMqBus.FromHost("invalid-host-that-does-not-exist", NullLogger<RabbitMqBus>.Instance);

        var ex = await Assert.ThrowsAsync<MessageBusException>(() =>
            invalidBus.PublishAsync(new TestMessage { Text = "test", SentAt = DateTime.UtcNow }));

        Assert.Equal(MessageFaultKind.Transient, ex.Kind);
        Assert.True(ex.IsTransient);
        Assert.Equal("rabbitmq", ex.Transport);
    }

    [Fact]
    public async Task Subscribe_HandlerThrows_MessageIsRequeued()
    {
        await using var bus = CreateBus();
        var attemptCount = 0;
        var firstAttempt = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondAttempt = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var subscription = await bus.SubscribeAsync<TestMessage>((message, ct) =>
        {
            var count = Interlocked.Increment(ref attemptCount);

            if (count == 1)
            {
                firstAttempt.TrySetResult(true);
                throw new InvalidOperationException("Simulated handler failure");
            }

            if (count == 2)
            {
                secondAttempt.TrySetResult(true);
                return Task.CompletedTask;
            }

            return Task.CompletedTask;
        });

        await bus.PublishAsync(new TestMessage
        {
            Text = $"retry-test-{Guid.NewGuid()}",
            SentAt = DateTime.UtcNow
        });

        await AwaitOrTimeout(firstAttempt.Task, seconds: 5);
        await AwaitOrTimeout(secondAttempt.Task, seconds: 5);

        Assert.Equal(2, attemptCount);
    }

    [Fact]
    public async Task Subscribe_HandlerSucceeds_MessageNotRedelivered()
    {
        await using var bus = CreateBus();
        var received = new TaskCompletionSource<TestMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var attemptCount = 0;

        await using var subscription = await bus.SubscribeAsync<TestMessage>((message, ct) =>
        {
            Interlocked.Increment(ref attemptCount);
            received.TrySetResult(message);
            return Task.CompletedTask;
        });

        var messageText = $"ack-test-{Guid.NewGuid()}";
        await bus.PublishAsync(new TestMessage { Text = messageText, SentAt = DateTime.UtcNow });

        var result = await AwaitOrTimeout(received.Task);
        Assert.Equal(messageText, result.Text);

        await Task.Delay(1000);
        Assert.Equal(1, attemptCount);
    }

    [Fact]
    public async Task Publish_MissingMessageTypeAttribute_ThrowsInvalidOperationException()
    {
        await using var bus = CreateBus();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bus.PublishAsync(new MessageWithoutAttribute { Data = "test" }));
    }

    [Fact]
    public async Task Subscribe_MissingMessageTypeAttribute_ThrowsInvalidOperationException()
    {
        await using var bus = CreateBus();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bus.SubscribeAsync<MessageWithoutAttribute>((msg, ct) => Task.CompletedTask));
    }

    [Fact]
    public async Task Publish_AfterDispose_ThrowsObjectDisposedException()
    {
        var bus = CreateBus();
        await bus.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            bus.PublishAsync(new TestMessage { Text = "test", SentAt = DateTime.UtcNow }));
    }

    [Fact]
    public async Task Subscribe_AfterDispose_ThrowsObjectDisposedException()
    {
        var bus = CreateBus();
        await bus.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            bus.SubscribeAsync<TestMessage>((msg, ct) => Task.CompletedTask));
    }
}

public class MessageWithoutAttribute
{
    public string Data { get; set; } = "";
}
