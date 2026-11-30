using Amazon.EventBridge;
using Amazon.EventBridge.Model;
using Amazon.Runtime;
using Amazon.SQS;
using Amazon.SQS.Model;
using deeplynx.helpers.messaging;
using deeplynx.interfaces;
using deeplynx.models;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace deeplynx.tests.Messaging;

/// <summary>
/// Integration tests for EventBridge + SQS message bus using LocalStack.
/// Tests the full flow: Publish to EventBridge → Route via rule → Consume from SQS
/// </summary>
[Collection("Test Suite Collection")]
public class EventBridgeSqsBusTests : IntegrationTestBase, IAsyncLifetime
{
    private const string QueueName = "test-nexus-events";
    private const string RuleName = "test-nexus-rule";
    private const string BusName = "default";
    private const string Source = "nexus";

    // LocalStack accepts any credentials; explicit ones keep the tests independent of the environment.
    private static readonly BasicAWSCredentials Credentials = new("test", "test");

    private readonly TestSuiteFixture _fixture;
    private IContainer? _localStackContainer;
    private string? _localStackEndpoint;
    private string? _queueUrl;
    private IAmazonEventBridge? _eventBridgeClient;
    private IAmazonSQS? _sqsClient;

    public EventBridgeSqsBusTests(TestSuiteFixture fixture) : base(fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await base.InitializeAsync();

        // Start LocalStack container
        _localStackContainer = new ContainerBuilder()
            .WithImage("localstack/localstack:3.8.1")
            .WithPortBinding(4566, true)
            .WithEnvironment("SERVICES", "events,sqs")
            .WithEnvironment("AWS_REGION", "us-east-1")
            .WithEnvironment("AWS_ACCESS_KEY_ID", "test")
            .WithEnvironment("AWS_SECRET_ACCESS_KEY", "test")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Ready."))
            .Build();

        await _localStackContainer.StartAsync();

        var host = _localStackContainer.Hostname;
        var port = _localStackContainer.GetMappedPublicPort(4566);
        _localStackEndpoint = $"http://{host}:{port}";

        // Initialize AWS clients
        var eventBridgeConfig = new AmazonEventBridgeConfig
        {
            ServiceURL = _localStackEndpoint,
            AuthenticationRegion = "us-east-1"
        };
        _eventBridgeClient = new AmazonEventBridgeClient(Credentials, eventBridgeConfig);

        var sqsConfig = new AmazonSQSConfig
        {
            ServiceURL = _localStackEndpoint,
            AuthenticationRegion = "us-east-1"
        };
        _sqsClient = new AmazonSQSClient(Credentials, sqsConfig);

        // Set up EventBridge → SQS infrastructure
        await SetupInfrastructureAsync();
    }

    public new async Task DisposeAsync()
    {
        _eventBridgeClient?.Dispose();
        _sqsClient?.Dispose();

        if (_localStackContainer != null)
        {
            await _localStackContainer.DisposeAsync();
        }

        await base.DisposeAsync();
    }

    private async Task SetupInfrastructureAsync()
    {
        // Create SQS queue
        var createQueueResponse = await _sqsClient!.CreateQueueAsync(new CreateQueueRequest
        {
            QueueName = QueueName,
            Attributes = new Dictionary<string, string>
            {
                { "VisibilityTimeout", "30" },
                { "ReceiveMessageWaitTimeSeconds", "20" }
            }
        });
        _queueUrl = createQueueResponse.QueueUrl;

        // Get queue ARN
        var attributesResponse = await _sqsClient.GetQueueAttributesAsync(new GetQueueAttributesRequest
        {
            QueueUrl = _queueUrl,
            AttributeNames = ["QueueArn"]
        });
        var queueArn = attributesResponse.Attributes["QueueArn"];

        // Set queue policy to allow EventBridge
        var policy = $@"{{
            ""Version"": ""2012-10-17"",
            ""Statement"": [{{
                ""Effect"": ""Allow"",
                ""Principal"": {{
                    ""Service"": ""events.amazonaws.com""
                }},
                ""Action"": ""sqs:SendMessage"",
                ""Resource"": ""{queueArn}""
            }}]
        }}";

        await _sqsClient.SetQueueAttributesAsync(new SetQueueAttributesRequest
        {
            QueueUrl = _queueUrl,
            Attributes = new Dictionary<string, string> { { "Policy", policy } }
        });

        // Create EventBridge rule
        await _eventBridgeClient!.PutRuleAsync(new PutRuleRequest
        {
            Name = RuleName,
            EventBusName = BusName,
            EventPattern = $@"{{""source"":[""{Source}""]}}",
            State = RuleState.ENABLED
        });

        // Add SQS as target
        await _eventBridgeClient.PutTargetsAsync(new PutTargetsRequest
        {
            Rule = RuleName,
            EventBusName = BusName,
            Targets =
            [
                new Target
                {
                    Id = "1",
                    Arn = queueArn
                }
            ]
        });
    }

    private EventBridgeBus CreateBus()
    {
        var eventBridgeConfig = new AmazonEventBridgeConfig
        {
            ServiceURL = _localStackEndpoint,
            AuthenticationRegion = "us-east-1"
        };
        var eventBridgeClient = new AmazonEventBridgeClient(Credentials, eventBridgeConfig);

        var sqsConfig = new AmazonSQSConfig
        {
            ServiceURL = _localStackEndpoint,
            AuthenticationRegion = "us-east-1"
        };
        var sqsClient = new AmazonSQSClient(Credentials, sqsConfig);

        return new EventBridgeBus(
            eventBridgeClient,
            eventBusName: BusName,
            source: Source,
            sqsClient: sqsClient,
            queueUrl: _queueUrl);
    }

    private static async Task<T> AwaitOrTimeout<T>(Task<T> task, int seconds = 30)
    {
        var winner = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(seconds)));
        Assert.True(winner == task, $"Operation did not complete within {seconds}s");
        return await task;
    }

    [Fact]
    public async Task PublishToEventBridge_ReceiveViaSqs_RoundTripsMessage()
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
            Text = $"eventbridge-sqs-{Guid.NewGuid()}",
            SentAt = DateTime.UtcNow
        };

        await bus.PublishAsync(sent);

        var result = await AwaitOrTimeout(received.Task, seconds: 30);
        Assert.Equal(sent.Text, result.Text);
        Assert.Equal(sent.SentAt.ToString("o"), result.SentAt.ToString("o"));
    }

    [Fact]
    public async Task MultiplePublishes_AllReceived()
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
            .Select(i => $"multi-eb-sqs-{i}-{Guid.NewGuid()}")
            .ToList();

        foreach (var text in sentTexts)
        {
            await bus.PublishAsync(new TestMessage
            {
                Text = text,
                SentAt = DateTime.UtcNow
            });
        }

        await AwaitOrTimeout(allReceived.Task, seconds: 30);

        foreach (var text in sentTexts)
            Assert.Contains(text, seen);
    }

    [Fact]
    public async Task HandlerException_MessageRetriedBySqs()
    {
        await using var bus = CreateBus();
        var attemptCount = 0;
        var firstAttempt = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var secondAttempt = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        await using var subscription = await bus.SubscribeAsync<TestMessage>((message, ct) =>
        {
            var count = Interlocked.Increment(ref attemptCount);
            if (count == 1)
            {
                firstAttempt.TrySetResult(true);
                throw new InvalidOperationException("Simulated failure");
            }
            else
            {
                secondAttempt.TrySetResult(true);
                return Task.CompletedTask;
            }
        });

        await bus.PublishAsync(new TestMessage
        {
            Text = $"retry-test-{Guid.NewGuid()}",
            SentAt = DateTime.UtcNow
        });

        await AwaitOrTimeout(firstAttempt.Task, seconds: 30);
        await AwaitOrTimeout(secondAttempt.Task, seconds: 40);

        Assert.True(attemptCount >= 2, "Message should be retried after handler failure");
    }

    [Fact]
    public async Task Publish_WithNoSubscriber_StillSucceeds()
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

    // ────────────────────────────────────────────────────────────────
    //  EmbeddingCompletedSubscriber — real EventBridgeBus + real subscriber,
    //  with IInsightBusiness mocked so no database is involved.
    //  The test rule matches on source "nexus", so every detail-type
    //  published through the bus lands in the shared SQS queue.
    // ────────────────────────────────────────────────────────────────

    private static EmbeddingCompletedEvent CreateEmbeddingEvent() => new()
    {
        OrganizationId = 11,
        ProjectId = 22,
        RecordId = 33,
        JobId = $"job-{Guid.NewGuid()}"
    };

    private static (EmbeddingCompletedSubscriber Subscriber, ServiceProvider Provider) CreateEmbeddingSubscriber(
        EventBridgeBus bus, Mock<IInsightBusiness> business)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => business.Object);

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

        var result = await AwaitOrTimeout(received.Task, seconds: 30);
        await subscriber.StopAsync(CancellationToken.None);

        Assert.Equal(sent.OrganizationId, result.OrganizationId);
        Assert.Equal(sent.ProjectId, result.ProjectId);
        Assert.Equal(sent.RecordId, result.RecordId);
        Assert.Equal(sent.JobId, result.JobId);
    }

    [Fact]
    public async Task EmbeddingSubscriber_IgnoresOtherDetailTypes()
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

        // Same queue, different detail-type: must be skipped, not delivered and not fatal.
        await bus.PublishAsync(new TestMessage { Text = "not-an-embedding", SentAt = DateTime.UtcNow });
        var sent = CreateEmbeddingEvent();
        await bus.PublishAsync(sent);

        var result = await AwaitOrTimeout(received.Task, seconds: 30);
        await subscriber.StopAsync(CancellationToken.None);

        Assert.Equal(sent.JobId, result.JobId);
        business.Verify(
            b => b.HandleEmbeddingCompleted(It.IsAny<EmbeddingCompletedEvent>(), It.IsAny<CancellationToken>()),
            Times.Once);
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

        // Redelivery waits out the 30s SQS visibility timeout.
        var redelivered = await AwaitOrTimeout(secondAttempt.Task, seconds: 60);
        await subscriber.StopAsync(CancellationToken.None);

        Assert.Equal(sent.JobId, redelivered.JobId);
        Assert.True(attempts >= 2, "Message should reappear on the queue after the handler throws");
    }

    [Fact]
    public async Task EmbeddingSubscriber_WithoutSqsConfigured_DoesNotCrashHost()
    {
        // No SQS client or queue URL: SubscribeAsync throws, and the subscriber must
        // swallow that and keep retrying rather than fault ExecuteAsync.
        var eventBridgeClient = new AmazonEventBridgeClient(new AmazonEventBridgeConfig
        {
            ServiceURL = _localStackEndpoint,
            AuthenticationRegion = "us-east-1"
        });
        await using var bus = new EventBridgeBus(eventBridgeClient, BusName, Source);

        var business = new Mock<IInsightBusiness>();
        var (subscriber, provider) = CreateEmbeddingSubscriber(bus, business);
        await using var _ = provider;

        var startEx = await Record.ExceptionAsync(() => subscriber.StartAsync(CancellationToken.None));
        await Task.Delay(TimeSpan.FromSeconds(1));
        var stopEx = await Record.ExceptionAsync(() => subscriber.StopAsync(CancellationToken.None));

        Assert.Null(startEx);
        Assert.Null(stopEx);
        business.Verify(
            b => b.HandleEmbeddingCompleted(It.IsAny<EmbeddingCompletedEvent>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task EmbeddingSubscriber_StopAsync_StopsPolling()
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
        await AwaitOrTimeout(firstHandled.Task, seconds: 30);

        await subscriber.StopAsync(CancellationToken.None);
        await bus.PublishAsync(CreateEmbeddingEvent());
        await Task.Delay(TimeSpan.FromSeconds(3));

        Assert.Equal(1, handled);
    }
}
