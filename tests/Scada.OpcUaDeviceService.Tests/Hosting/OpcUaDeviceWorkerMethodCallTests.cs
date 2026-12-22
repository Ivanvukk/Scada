using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Scada.Domain.Devices;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Calling;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Hosting;

public sealed class OpcUaDeviceWorkerMethodCallTests : IAsyncDisposable
{
    private readonly FakeBrokerConnection _broker = new();
    private readonly SignalingTimeProvider _time = new();
    private readonly FakeTagValuePublisher _publisher = new();
    private readonly FakeDeviceConfigurationProvider _config = new();
    private readonly TagValuePipeline _pipeline;
    private readonly OpcUaDeviceWorker _worker;
    private readonly MethodCallHandler _handler;
    private readonly MethodCallConsumer _consumer;
    private readonly Channel<DeviceCommand> _commands = Channel.CreateUnbounded<DeviceCommand>();

    public OpcUaDeviceWorkerMethodCallTests()
    {
        _pipeline = new TagValuePipeline(_publisher, new DeadbandFilter(), _time, Options.Create(new PublishingOptions()),
            FakeMeterFactory.Metrics(), NullLogger<TagValuePipeline>.Instance);
        _publisher.RaiseBrokerAvailable();
        MethodCallConsumer? consumer = null;
        _worker = new OpcUaDeviceWorker(_config, new OpcUaUserIdentityFactory(new FakeCredentialProvider()), _pipeline,
            new FakeDeviceStatePublisher(), () => new FakeOpcUaConnection(), _commands, _time,
            NullLogger<OpcUaDeviceWorker>.Instance, () => consumer!);
        _handler = new MethodCallHandler(_worker, _time, new ListLogger<MethodCallHandler>());
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [DeviceIdConfiguration.Key] = Guid.NewGuid().ToString() })
            .Build();
        _consumer = consumer = new MethodCallConsumer(_broker.ConnectAsync, configuration, _handler, _time, new ListLogger<MethodCallConsumer>());
    }

    public async ValueTask DisposeAsync()
    {
        await _worker.StopAsync(CancellationToken.None);
        _worker.Dispose();
        await _consumer.StopAsync(CancellationToken.None);
        _consumer.Dispose();
        _handler.Dispose();
        await _pipeline.StopAsync(CancellationToken.None);
        _pipeline.Dispose();
    }

    private void SetProfile(InterfaceProfile profile)
    {
        var device = FakeDeviceConfigurationProvider.ValidDevice();
        DeviceSettingsSerializer.Serialize(device, new OpcUaSettings { EndpointUrl = "opc.tcp://localhost:4840", InterfaceProfile = profile });
        _config.Configuration = new DeviceConfiguration(device, []);
    }

    private async Task StartConnectedAsync(InterfaceProfile profile, bool startConsumer = true)
    {
        SetProfile(profile);
        await _pipeline.StartAsync(CancellationToken.None);
        if (startConsumer)
        {
            await _consumer.StartAsync(CancellationToken.None);
        }

        await _worker.StartAsync(CancellationToken.None);
        var watch = Stopwatch.StartNew();
        while (_worker.State != DeviceState.Connected)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), "Connected not reached within 10 s.");
            await Task.Delay(2);
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-11.6")]
    [Trait("Requirement", "SDS-CMP-07")]
    public async Task Device_with_a_companion_profile_declares_and_consumes_the_call_queue()
    {
        await StartConnectedAsync(InterfaceProfile.Euromap77);

        await _broker.NextAsync("consume");
        Assert.EndsWith(".call", Assert.Single(_broker.DeclaredQueues).Queue);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-11.6")]
    [Trait("Requirement", "SDS-CMP-07")]
    public async Task Device_with_profile_none_never_declares_the_call_queue()
    {
        // The consumer starts after the worker connected, so the flag the worker passed is still unread.
        await StartConnectedAsync(InterfaceProfile.None, startConsumer: false);
        Assert.False(_consumer.PendingActive);

        await _consumer.StartAsync(CancellationToken.None);
        await _consumer.StopAsync(CancellationToken.None);
        Assert.Equal(0, _broker.Connects);
        Assert.Empty(_broker.DeclaredQueues);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-11.6")]
    [Trait("Requirement", "SDS-CMP-07")]
    public async Task Profile_changed_from_euromap77_to_none_closes_the_call_queue_connection()
    {
        await StartConnectedAsync(InterfaceProfile.Euromap77);
        await _broker.NextAsync("consume");

        SetProfile(InterfaceProfile.None);
        _commands.Writer.TryWrite(DeviceCommand.DeviceConfig);

        await _broker.NextAsync("close");
        Assert.Equal(1, _broker.ConnectionCloses);
    }
}
