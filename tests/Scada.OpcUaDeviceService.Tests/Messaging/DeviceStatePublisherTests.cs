using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Scada.Domain.Devices;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Messaging;

public sealed class DeviceStatePublisherTests : IAsyncDisposable
{
    private static readonly Guid DeviceId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
    private static readonly TimeSpan HalfSecond = TimeSpan.FromMilliseconds(500);

    private readonly SignalingTimeProvider _time = new();
    private readonly ListLogger<DeviceStatePublisher> _log = new();
    private readonly Channel<DeviceStateMessage> _published = Channel.CreateUnbounded<DeviceStateMessage>();
    private readonly CancellationTokenSource _stop = new();
    private readonly DeviceStatePublisher _publisher;
    private Task? _run;

    public DeviceStatePublisherTests()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Device:Id"] = DeviceId.ToString() })
            .Build();
        _publisher = new DeviceStatePublisher(Options.Create(new RabbitMqOptions()), configuration, _time, _log);
    }

    /// <summary>Starts the publishing loops. <paramref name="failFirst"/> makes the first publish throw.</summary>
    private void Run(bool failFirst = false)
    {
        var calls = 0;
        _run = _publisher.RunAsync(
            (message, _) =>
            {
                if (failFirst && Interlocked.Increment(ref calls) == 1)
                {
                    throw new InvalidOperationException("broker channel closed");
                }

                _published.Writer.TryWrite(message);
                return ValueTask.CompletedTask;
            },
            _stop.Token);
    }

    private async Task<DeviceStateMessage> NextAsync() => await _published.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        if (_run is not null)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _run);
        }

        _stop.Dispose();
        _publisher.Dispose();
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-18.2")]
    [Trait("Requirement", "SDS-OPC-131")]
    [Trait("Requirement", "SDS-OPC-244")]
    public async Task Each_state_change_is_published_at_once_with_device_id_state_and_time()
    {
        Run();
        var now = _time.GetUtcNow().UtcDateTime;

        _publisher.Report(DeviceState.Connecting);
        _publisher.Report(DeviceState.Connected);

        Assert.Equal(new DeviceStateMessage(DeviceId, DeviceState.Connecting, false, now), await NextAsync());
        Assert.Equal(new DeviceStateMessage(DeviceId, DeviceState.Connected, false, now), await NextAsync());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-18.3")]
    [Trait("Requirement", "SDS-OPC-132")]
    public async Task Current_state_is_republished_every_500_ms()
    {
        Run();
        Assert.Equal(HalfSecond, await _time.NextTimerAsync());
        _publisher.Report(DeviceState.Misconfigured);
        Assert.Equal(DeviceState.Misconfigured, (await NextAsync()).State);

        _time.Fake.Advance(HalfSecond - TimeSpan.FromMilliseconds(1));
        Assert.False(_published.Reader.TryRead(out _));
        _time.Fake.Advance(TimeSpan.FromMilliseconds(1));
        var first = await NextAsync();
        _time.Fake.Advance(HalfSecond);
        var second = await NextAsync();

        Assert.Equal(DeviceState.Misconfigured, first.State);
        Assert.Equal(DeviceState.Misconfigured, second.State);
        Assert.Equal(HalfSecond, second.Timestamp - first.Timestamp);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-18.3")]
    [Trait("Requirement", "SDS-OPC-132")]
    [Trait("Requirement", "SDS-OPC-123")]
    public async Task Heartbeat_before_any_change_reports_stopped()
    {
        Run();
        Assert.Equal(HalfSecond, await _time.NextTimerAsync());

        _time.Fake.Advance(HalfSecond);

        Assert.Equal(new DeviceStateMessage(DeviceId, DeviceState.Stopped, false, _time.GetUtcNow().UtcDateTime), await NextAsync());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-18.2")]
    [Trait("Requirement", "FDS-OPC-20.2")]
    [Trait("Requirement", "SDS-OPC-141")]
    public async Task Failed_publish_is_logged_and_later_messages_are_still_published()
    {
        Run(failFirst: true);

        _publisher.Report(DeviceState.Connecting);
        _publisher.Report(DeviceState.Connected);

        Assert.Equal(DeviceState.Connected, (await NextAsync()).State);
        Assert.Contains(_log.Entries, e => e.Level == LogLevel.Error && e.Exception is InvalidOperationException);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-18.2")]
    [Trait("Requirement", "FDS-OPC-17.8")]
    [Trait("Requirement", "FDS-OPC-18.4")]
    [Trait("Requirement", "SDS-OPC-97")]
    [Trait("Requirement", "SDS-OPC-244")]
    public void Message_body_matches_the_wire_contract_with_the_state_as_integer()
    {
        var message = new DeviceStateMessage(DeviceId, DeviceState.Misconfigured, true, new DateTime(2026, 12, 14, 9, 30, 0, 125, DateTimeKind.Utc));

        using var body = JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(message, MessageSerializer.Options));

        Assert.Equal(["deviceId", "state", "configurationOutdated", "timestamp"], body.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.True(body.RootElement.GetProperty("configurationOutdated").GetBoolean());
        Assert.Equal("0f8fad5b-d9cb-469f-a165-70867728950e", body.RootElement.GetProperty("deviceId").GetString());
        Assert.Equal(5, body.RootElement.GetProperty("state").GetInt32());
        Assert.Equal("2026-12-14T09:30:00.125Z", body.RootElement.GetProperty("timestamp").GetString());
    }

    [Theory]
    [InlineData(DeviceState.Stopped, 0)]
    [InlineData(DeviceState.Connecting, 1)]
    [InlineData(DeviceState.Connected, 2)]
    [InlineData(DeviceState.Faulted, 4)]
    [InlineData(DeviceState.Misconfigured, 5)]
    [Trait("Requirement", "FDS-OPC-18.2")]
    [Trait("Requirement", "SDS-OPC-244")]
    [Trait("Requirement", "SDS-OPC-318")]
    public void State_is_written_as_its_wire_contract_number(DeviceState state, int expected)
    {
        var body = JsonSerializer.SerializeToElement(new DeviceStateMessage(DeviceId, state, false, DateTime.UnixEpoch), MessageSerializer.Options);

        Assert.Equal(expected, body.GetProperty("state").GetInt32());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-18.2")]
    [Trait("Requirement", "SDS-OPC-131")]
    [Trait("Requirement", "SDS-OPC-271")]
    public void State_messages_go_to_durable_topic_exchange_scada_device_state_with_routing_key_device_id()
    {
        Assert.Equal("scada.device-state", MessageContracts.DeviceStateExchange);
        Assert.Equal("topic", MessageContracts.DeviceStateExchangeType);
        Assert.True(MessageContracts.DeviceStateExchangeDurable);
        Assert.Equal("device.0f8fad5b-d9cb-469f-a165-70867728950e", MessageContracts.DeviceStateRoutingKey(DeviceId));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.1")]
    [Trait("Requirement", "FDS-OPC-18.2")]
    [Trait("Requirement", "SDS-OPC-272")]
    [Trait("Requirement", "SDS-OPC-299")]
    public void Tag_values_and_device_state_are_published_transient_json_with_a_new_message_id_and_the_publish_time()
    {
        var now = new DateTimeOffset(2026, 12, 14, 9, 30, 0, 125, TimeSpan.Zero);

        var first = MessageContracts.TransientJson(now);
        var second = MessageContracts.TransientJson(now);

        Assert.Equal(DeliveryModes.Transient, first.DeliveryMode);
        Assert.Equal(1, (int)first.DeliveryMode);
        Assert.Equal("application/json", first.ContentType);
        Assert.True(Guid.TryParse(first.MessageId, out _));
        Assert.True(Guid.TryParse(second.MessageId, out _));
        Assert.NotEqual(first.MessageId, second.MessageId);
        Assert.Equal(now.ToUnixTimeSeconds(), first.Timestamp.UnixTime);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-18.2")]
    [Trait("Requirement", "FDS-OPC-18.3")]
    [Trait("Requirement", "FDS-OPC-18.4")]
    [Trait("Requirement", "SDS-OPC-244")]
    [Trait("Requirement", "SDS-OPC-298")]
    public async Task Configuration_outdated_is_carried_by_state_changes_and_heartbeats_until_cleared()
    {
        Run();
        Assert.Equal(HalfSecond, await _time.NextTimerAsync());

        _publisher.ReportConfigurationOutdated(true);
        _publisher.Report(DeviceState.Connected);
        Assert.True((await NextAsync()).ConfigurationOutdated);
        _time.Fake.Advance(HalfSecond);
        var heartbeat = await NextAsync();
        Assert.Equal(DeviceState.Connected, heartbeat.State);
        Assert.True(heartbeat.ConfigurationOutdated);

        _publisher.ReportConfigurationOutdated(false);
        _time.Fake.Advance(HalfSecond);
        Assert.False((await NextAsync()).ConfigurationOutdated);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-18.2")]
    [Trait("Requirement", "FDS-OPC-18.3")]
    [Trait("Requirement", "SDS-OPC-300")]
    public async Task Change_queue_is_bounded_and_drops_the_oldest_change()
    {
        var start = _time.GetUtcNow().UtcDateTime;
        const int extra = 50;
        for (var i = 0; i < DeviceStatePublisher.ChangeQueueCapacity + extra; i++)
        {
            _publisher.Report(DeviceState.Connected);
            _time.Fake.Advance(TimeSpan.FromMilliseconds(1));
        }

        Run();

        var first = await NextAsync();
        Assert.Equal(start.AddMilliseconds(extra), first.Timestamp);
        for (var i = 1; i < DeviceStatePublisher.ChangeQueueCapacity; i++)
        {
            await NextAsync();
        }

        Assert.False(_published.Reader.TryRead(out _));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-18.2")]
    [Trait("Requirement", "FDS-OPC-18.3")]
    [Trait("Requirement", "SDS-OPC-308")]
    public async Task Change_read_while_the_broker_connection_is_not_open_is_dropped_without_error()
    {
        // No broker connection was ever opened: the change is dropped, not published, kept, or thrown.
        var publish = _publisher.PublishToBrokerAsync(new DeviceStateMessage(DeviceId, DeviceState.Connecting, false, DateTime.UnixEpoch),
            CancellationToken.None);

        Assert.True(publish.IsCompletedSuccessfully);
        await publish;
        Assert.Empty(_log.Entries);
    }
}
