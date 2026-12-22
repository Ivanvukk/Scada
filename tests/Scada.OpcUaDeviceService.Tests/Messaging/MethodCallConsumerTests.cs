using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Calling;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Messaging;

public sealed class MethodCallConsumerTests : IAsyncDisposable
{
    private readonly Guid _deviceId = Guid.NewGuid();
    private readonly FakeBrokerConnection _broker = new();
    private readonly SignalingTimeProvider _time = new();
    private readonly FakeTagValuePublisher _publisher = new();
    private readonly FakeDeviceConfigurationProvider _config = new();
    private readonly FakeMethodSession _server = new();
    private readonly FakeOpcUaConnection _connection = new();
    private readonly TagValuePipeline _pipeline;
    private readonly OpcUaDeviceWorker _worker;
    private readonly MethodCallHandler _handler;
    private readonly MethodCallConsumer _consumer;

    public MethodCallConsumerTests()
    {
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), []);
        _connection.Session = _server.Session;
        _pipeline = new TagValuePipeline(_publisher, new DeadbandFilter(), _time, Options.Create(new PublishingOptions()),
            FakeMeterFactory.Metrics(), NullLogger<TagValuePipeline>.Instance);
        _publisher.RaiseBrokerAvailable();
        _worker = new OpcUaDeviceWorker(_config, new OpcUaUserIdentityFactory(new FakeCredentialProvider()), _pipeline,
            new FakeDeviceStatePublisher(), () => _connection, Channel.CreateUnbounded<DeviceCommand>(), _time, NullLogger<OpcUaDeviceWorker>.Instance);
        _handler = new MethodCallHandler(_worker, _time, new ListLogger<MethodCallHandler>());
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [DeviceIdConfiguration.Key] = _deviceId.ToString() })
            .Build();
        _consumer = new MethodCallConsumer(_broker.ConnectAsync, configuration, _handler, _time, new ListLogger<MethodCallConsumer>());
    }

    public async ValueTask DisposeAsync()
    {
        await _consumer.StopAsync(CancellationToken.None);
        _consumer.Dispose();
        _handler.Dispose();
        await _worker.StopAsync(CancellationToken.None);
        _worker.Dispose();
        await _pipeline.StopAsync(CancellationToken.None);
        _pipeline.Dispose();
    }

    private static async Task Eventually(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), "Condition not reached within 10 s.");
            await Task.Delay(2);
        }
    }

    private static byte[] RequestBody(string methodName)
        => JsonSerializer.SerializeToUtf8Bytes(new MethodCallRequest("IMM_1", "Jobs", methodName, [], DateTime.UtcNow), MessageSerializer.Options);

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.9")]
    [Trait("Requirement", "FDS-CMP-11.6")]
    [Trait("Requirement", "SDS-CMP-07")]
    [Trait("Requirement", "SDS-CMP-70")]
    public async Task Call_queue_is_declared_non_durable_and_exclusive_only_while_active()
    {
        await _consumer.StartAsync(CancellationToken.None);
        _consumer.SetActive(true);
        await _broker.NextAsync("consume");

        var declared = Assert.Single(_broker.DeclaredQueues);
        Assert.Equal(($"scada.device.{_deviceId:D}.call", false, true), declared);

        _consumer.SetActive(false);
        await _broker.NextAsync("close");
        Assert.Equal(1, _broker.ConnectionCloses);

        _consumer.SetActive(true);
        await _broker.NextAsync("consume");
        Assert.Equal(2, _broker.Connects);
        Assert.Equal(2, _broker.Declares);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-11.6")]
    [Trait("Requirement", "SDS-CMP-07")]
    public async Task Inactive_consumer_opens_no_connection()
    {
        await _consumer.StartAsync(CancellationToken.None);
        _consumer.SetActive(false);
        await _consumer.StopAsync(CancellationToken.None);

        Assert.Equal(0, _broker.Connects);
        Assert.Equal(0, _broker.Declares);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.9")]
    [Trait("Requirement", "FDS-CMP-07.10")]
    [Trait("Requirement", "SDS-CMP-70")]
    [Trait("Requirement", "SDS-CMP-71")]
    public async Task Request_is_acknowledged_on_receipt_never_requeued_and_replied_to_reply_to_with_its_correlation_id()
    {
        _server.OnCall = _ => new CallMethodResult { StatusCode = StatusCodes.BadInvalidState };
        await _pipeline.StartAsync(CancellationToken.None);
        await _worker.StartAsync(CancellationToken.None);
        await Eventually(() => _worker.State == DeviceState.Connected);
        await _consumer.StartAsync(CancellationToken.None);
        _consumer.SetActive(true);
        await _broker.NextAsync("consume");

        await _broker.DeliverAsync(7, "reply-queue", "corr-7", RequestBody("StartJob"));
        await _broker.NextAsync("publish");

        Assert.Equal((7ul, false), Assert.Single(_broker.Acks));
        Assert.Equal(0, _broker.Nacks);
        var (routingKey, correlationId, body) = Assert.Single(_broker.Publishes);
        Assert.Equal("reply-queue", routingKey);
        Assert.Equal("corr-7", correlationId);
        Assert.Equal($$"""{"result":0,"statusCode":{{StatusCodes.BadInvalidState.Code}},"reason":null,"outputs":[]}""", Encoding.UTF8.GetString(body));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.10")]
    [Trait("Requirement", "SDS-CMP-71")]
    public async Task Unreadable_request_is_acknowledged_and_not_requeued()
    {
        await _consumer.StartAsync(CancellationToken.None);
        _consumer.SetActive(true);
        await _broker.NextAsync("consume");

        await _broker.DeliverAsync(3, "reply-queue", "corr-3", "not json"u8.ToArray());

        Assert.Equal((3ul, false), Assert.Single(_broker.Acks));
        Assert.Equal(0, _broker.Nacks);
        Assert.Empty(_broker.Publishes);
    }
}
