using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.Tests.Fakes;
using Scada.OpcUaDeviceService.Writing;

namespace Scada.OpcUaDeviceService.Tests.Messaging;

public sealed class WriteRequestConsumerTests : IDisposable
{
    private readonly FakeBrokerConnection _broker = new();
    private readonly SignalingTimeProvider _time = new();
    private readonly ListLogger<WriteRequestConsumer> _log = new();
    private readonly WriteRequestHandler _handler;
    private readonly WriteRequestConsumer _consumer;

    public WriteRequestConsumerTests()
    {
        // A worker that never started has no loaded configuration. These tests send no write request.
        var worker = new OpcUaDeviceWorker(null!, null!, null!, null!, null!, null!, _time, new ListLogger<OpcUaDeviceWorker>());
        _handler = new WriteRequestHandler(worker, _time, new ListLogger<WriteRequestHandler>());
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [DeviceIdConfiguration.Key] = Guid.NewGuid().ToString() })
            .Build();
        _consumer = new WriteRequestConsumer(_broker.ConnectAsync, configuration, _handler, _time, _log);
    }

    public void Dispose()
    {
        _consumer.Dispose();
        _handler.Dispose();
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.21")]
    [Trait("Requirement", "SDS-OPC-333")]
    [Trait("Requirement", "SDS-OPC-335")]
    public async Task Declare_refused_with_405_is_repeated_every_5000_ms_until_it_succeeds()
    {
        _broker.DeclareFailures.Enqueue(FakeBrokerConnection.ResourceLocked());
        _broker.DeclareFailures.Enqueue(FakeBrokerConnection.ResourceLocked());

        await _consumer.StartAsync(CancellationToken.None);
        await _broker.NextAsync("declare");
        Assert.Equal(TimeSpan.FromMilliseconds(5000), await _time.NextTimerAsync());
        _time.Fake.Advance(TimeSpan.FromMilliseconds(4999));
        Assert.Equal(1, _broker.Declares);

        _time.Fake.Advance(TimeSpan.FromMilliseconds(1));
        await _broker.NextAsync("declare");
        Assert.Equal(TimeSpan.FromMilliseconds(5000), await _time.NextTimerAsync());
        _time.Fake.Advance(TimeSpan.FromMilliseconds(5000));
        await _broker.NextAsync("consume");

        Assert.Equal(3, _broker.Declares);
        Assert.Equal(1, _broker.Consumes);
        Assert.Equal(1, _broker.Connects);
        await _consumer.StopAsync(CancellationToken.None);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.21")]
    [Trait("Requirement", "SDS-OPC-334")]
    public async Task Recovery_of_the_connection_declares_and_consumes_the_write_queue_again()
    {
        await _consumer.StartAsync(CancellationToken.None);
        await _broker.NextAsync("consume");

        await _broker.RaiseRecoverySucceededAsync();
        await _broker.NextAsync("consume");

        Assert.Equal(2, _broker.Declares);
        Assert.Equal(2, _broker.Consumes);
        Assert.Equal(1, _broker.Connects);
        await _consumer.StopAsync(CancellationToken.None);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.21")]
    [Trait("Requirement", "SDS-OPC-333")]
    [Trait("Requirement", "SDS-OPC-334")]
    [Trait("Requirement", "SDS-OPC-335")]
    public async Task Shutdown_of_the_connection_restarts_the_loop_which_consumes_once_the_connection_is_open()
    {
        await _consumer.StartAsync(CancellationToken.None);
        await _broker.NextAsync("consume");

        _broker.IsOpen = false;
        await _broker.RaiseShutdownAsync();
        Assert.Equal(TimeSpan.FromMilliseconds(5000), await _time.NextTimerAsync());
        _broker.IsOpen = true;
        _time.Fake.Advance(TimeSpan.FromMilliseconds(5000));
        await _broker.NextAsync("consume");

        Assert.Equal(2, _broker.Declares);
        Assert.Equal(2, _broker.Consumes);
        await _consumer.StopAsync(CancellationToken.None);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.21")]
    [Trait("Requirement", "SDS-OPC-335")]
    public async Task Cancellation_ends_the_wait_and_the_loop()
    {
        _broker.DeclareFailures.Enqueue(FakeBrokerConnection.ResourceLocked());
        await _consumer.StartAsync(CancellationToken.None);
        await _broker.NextAsync("declare");
        await _time.NextTimerAsync();

        await _consumer.StopAsync(CancellationToken.None);
        _time.Fake.Advance(TimeSpan.FromMilliseconds(5000));

        Assert.True(_consumer.ExecuteTask!.IsCompletedSuccessfully);
        Assert.Equal(1, _broker.Declares);
        Assert.Equal(0, _broker.Consumes);
        Assert.Equal(1, _log.Count(LogLevel.Error));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.21")]
    [Trait("Requirement", "SDS-OPC-336")]
    public void Broker_connections_request_a_heartbeat_of_10_s()
    {
        Assert.Equal(TimeSpan.FromSeconds(10), RabbitMqOptions.RequestedHeartbeat);
    }
}
