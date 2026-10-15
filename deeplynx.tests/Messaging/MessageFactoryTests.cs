using deeplynx.helpers.messaging;
using deeplynx.interfaces.messaging;
using Microsoft.Extensions.DependencyInjection;

namespace deeplynx.tests.Messaging;

// ────────────────────────────────────────────────────────────────
//  Factory tests — exercise AddNexusMessaging()'s provider wiring.
//  These mutate process-wide env vars, so they live in a dedicated
//  collection with parallelization disabled (see collection def below).
// ────────────────────────────────────────────────────────────────
[Collection("Test Suite Collection")]
public class MessagingFactoryTests : IntegrationTestBase
{
    private readonly TestSuiteFixture _fixture;

    public MessagingFactoryTests(TestSuiteFixture fixture) : base(fixture)
    {
        _fixture = fixture;
    }

    private static async Task WithEnvAsync(
        string? provider, string? uri, string? host, Func<ServiceProvider, Task> use)
    {
        var origProvider = Environment.GetEnvironmentVariable("MESSAGING_PROVIDER");
        var origUri = Environment.GetEnvironmentVariable("RABBITMQ_URI");
        var origHost = Environment.GetEnvironmentVariable("RABBITMQ_HOST");

        Environment.SetEnvironmentVariable("MESSAGING_PROVIDER", provider);
        Environment.SetEnvironmentVariable("RABBITMQ_URI", uri);
        Environment.SetEnvironmentVariable("RABBITMQ_HOST", host);
        try
        {
            var services = new ServiceCollection();
            services.AddLogging();              // NoOpMessageBus needs ILogger<>
            services.AddNexusMessaging();
            await using var sp = services.BuildServiceProvider();
            await use(sp);                      // resolve while env vars are still set
        }
        finally
        {
            Environment.SetEnvironmentVariable("MESSAGING_PROVIDER", origProvider);
            Environment.SetEnvironmentVariable("RABBITMQ_URI", origUri);
            Environment.SetEnvironmentVariable("RABBITMQ_HOST", origHost);
        }
    }

    [Fact]
    public async Task RabbitMqProvider_RegistersRabbitMqBus()
    {
        await WithEnvAsync("rabbitmq", uri: _fixture.RabbitMqConnectionString, host: null, use: sp =>
        {
            var bus = sp.GetRequiredService<RabbitMqBus>();

            // Publisher and subscriber resolve to the same singleton bus instance.
            Assert.Same(bus, sp.GetRequiredService<IMessagePublisher>());
            Assert.Same(bus, sp.GetRequiredService<IMessageSubscriber>());
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task RabbitMqProvider_ViaHost_RegistersRabbitMqBus()
    {
        await WithEnvAsync("rabbitmq", uri: null, host: "localhost", use: sp =>
        {
            Assert.NotNull(sp.GetRequiredService<RabbitMqBus>());
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("none")]
    public async Task NoProvider_RegistersNoOpBus(string? provider)
    {
        await WithEnvAsync(provider, uri: null, host: null, use: sp =>
        {
            var pub = sp.GetRequiredService<IMessagePublisher>();
            var sub = sp.GetRequiredService<IMessageSubscriber>();

            // The no-op branch registers two independent singletons, so the
            // publisher and subscriber are each a NoOpMessageBus but NOT the
            // same instance (unlike the rabbitmq branch, which shares one bus).
            Assert.Equal("NoOpMessageBus", pub.GetType().Name);
            Assert.Equal("NoOpMessageBus", sub.GetType().Name);
            Assert.Null(sp.GetService<RabbitMqBus>());    // RabbitMqBus not registered
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("none", false)]
    [InlineData("rabbitmq", true)]
    [InlineData("eventbridge", true)]
    public void IsMessagingEnabled_ReflectsProvider(string? provider, bool expected)
    {
        var orig = Environment.GetEnvironmentVariable("MESSAGING_PROVIDER");
        Environment.SetEnvironmentVariable("MESSAGING_PROVIDER", provider);
        try
        {
            Assert.Equal(expected, MessagingServiceFactory.IsMessagingEnabled());
        }
        finally
        {
            Environment.SetEnvironmentVariable("MESSAGING_PROVIDER", orig);
        }
    }

    [Fact]
    public async Task UnknownProvider_Throws()
    {
        // AddNexusMessaging throws at registration time for unknown providers,
        // so the throw happens inside WithEnvAsync before any resolve.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            WithEnvAsync("banana", uri: null, host: null, use: _ => Task.CompletedTask));
    }

    [Fact]
    public async Task EventBridgeProvider_RegistersEventBridgeBus()
    {
        // Set minimal EventBridge config (endpoint is optional for registration)
        var origEndpoint = Environment.GetEnvironmentVariable("EVENTBRIDGE_ENDPOINT_URL");
        Environment.SetEnvironmentVariable("EVENTBRIDGE_ENDPOINT_URL", "http://localhost:4566");

        try
        {
            await WithEnvAsync("eventbridge", uri: null, host: null, use: sp =>
            {
                var bus = sp.GetRequiredService<EventBridgeBus>();

                // Publisher and subscriber resolve to the same singleton bus instance
                Assert.Same(bus, sp.GetRequiredService<IMessagePublisher>());
                Assert.Same(bus, sp.GetRequiredService<IMessageSubscriber>());
                return Task.CompletedTask;
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable("EVENTBRIDGE_ENDPOINT_URL", origEndpoint);
        }
    }

    [Fact]
    public async Task EventGridProvider_ThrowsNotImplemented()
    {
        await Assert.ThrowsAsync<NotImplementedException>(() =>
            WithEnvAsync("eventgrid", uri: null, host: null, use: _ => Task.CompletedTask));
    }
}