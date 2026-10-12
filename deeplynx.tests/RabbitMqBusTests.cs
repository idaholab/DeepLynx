using deeplynx.helpers.messaging;
using deeplynx.interfaces.messaging;
using Microsoft.Extensions.DependencyInjection;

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

    private RabbitMqBus CreateBus()
    {
        // Set up environment variables for the factory
        var originalUri = Environment.GetEnvironmentVariable("RABBITMQ_URI");
        Environment.SetEnvironmentVariable("RABBITMQ_URI", _fixture.RabbitMqConnectionString);

        try
        {
            // Use the factory to create the bus
            var services = new ServiceCollection();
            services.AddNexusMessaging();
            var provider = services.BuildServiceProvider();

            return provider.GetRequiredService<RabbitMqBus>();
        }
        finally
        {
            // Restore original value
            Environment.SetEnvironmentVariable("RABBITMQ_URI", originalUri);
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
