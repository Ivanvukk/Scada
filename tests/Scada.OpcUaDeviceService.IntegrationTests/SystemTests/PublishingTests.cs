using System.Globalization;
using Microsoft.Extensions.Logging;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section O of the general integration test plan: publishing and the broker.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class PublishingTests(RigFixture rig, ITestOutputHelper output)
{
    private const string BrokerAvailable = "Message broker is available";
    private const string LatencyToxic = "slow-acks";

    [Fact]
    [Trait("TestCase", "IT-SVC-20")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-15.1")]
    public async Task Each_value_change_is_published_in_order()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var node = client.TestNode(RigFixture.LoadNode(900));
        await client.WriteAsync(node, new Variant(0));
        var tag = new TestTag("Changing", node.ToString()!, DataType.Int32);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc20", Tags = [tag] };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, [tag.Id]);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForValuesAsync(consumer, [tag]);

        var skip = consumer.Values.Count;
        for (var value = 1; value <= 5; value++)
        {
            await client.WriteAsync(node, new Variant(value));
            var expected = value;
            await Eventually.HoldsAsync(() => consumer.Values.Skip(skip).Any(v => v.Value.GetInt32() == expected), Eventually.DefaultDeadline,
                $"value {expected} is published");
        }

        Assert.Equal([1, 2, 3, 4, 5], consumer.Values.Skip(skip).Select(v => v.Value.GetInt32()));
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-21")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-15.4")]
    public async Task Slow_broker_acknowledgements_do_not_make_the_service_miss_notifications()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var node = client.TestNode(RigFixture.LoadNode(901));
        await client.WriteAsync(node, new Variant(0));
        // Sampled faster than it changes, so the server sees every change; each change carries its own source timestamp.
        var tag = new TestTag("EveryHundredMs", node.ToString()!, DataType.Int32, ScanRate: 25);
        // A server queue of 10 keeps both changes when timer jitter puts two writes into one 100 ms publishing interval.
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = rig.ServiceEndpointUrl,
            DeviceName = "Svc21",
            Tags = [tag],
            ExtraSettings = new Dictionary<string, string> { ["QueueSize"] = "10" }
        };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, [tag.Id]);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForValuesAsync(consumer, [tag]);

        var start = DateTime.UtcNow;
        await rig.Proxies.AddToxicAsync(RigFixture.RabbitMqProxy, LatencyToxic, "latency", "downstream", new Dictionary<string, int> { ["latency"] = 10000 });
        var value = 0;
        try
        {
            value = await ChangeEveryHundredMsAsync(client, node, start, value, TimeSpan.FromSeconds(5));
        }
        finally
        {
            await rig.Proxies.RemoveToxicAsync(RigFixture.RabbitMqProxy, LatencyToxic);
        }

        value = await ChangeEveryHundredMsAsync(client, node, start, value, TimeSpan.FromSeconds(1));
        var last = value;
        await Eventually.HoldsAsync(() => consumer.Values.Any(v => v.Value.GetInt32() == last), TimeSpan.FromSeconds(20),
            "the last change is published once the acknowledgements are fast again");

        var timestamps = consumer.Values.Where(v => v.Value.GetInt32() >= 1)
            .Select(v => DateTime.Parse(v.Timestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind))
            .Order().ToList();
        Assert.Equal(last, timestamps.Count);
        // The source timestamps are set by the test 100 ms apart, so this bound has no jitter: 150 ms fails on one missed change (200 ms).
        for (var i = 1; i < timestamps.Count; i++)
        {
            Assert.InRange(timestamps[i] - timestamps[i - 1], TimeSpan.Zero, TimeSpan.FromMilliseconds(150));
        }
    }

    /// <summary>
    /// Writes value+1, value+2, … every 100 ms for <paramref name="period"/>, each with the source timestamp start + n × 100 ms.
    /// Returns the last value written.
    /// </summary>
    private static async Task<int> ChangeEveryHundredMsAsync(OpcUaTestClient client, NodeId node, DateTime start, int value, TimeSpan period)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        var until = DateTime.UtcNow + period;
        while (DateTime.UtcNow < until && await timer.WaitForNextTickAsync())
        {
            value++;
            await client.WriteAsync(node, new DataValue(new Variant(value), StatusCodes.Good, start.AddMilliseconds(100 * value)));
        }

        return value;
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-22")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-15.8")]
    [Trait("Requirement", "FDS-OPC-20.8")]
    public async Task After_a_broker_outage_the_current_value_of_every_tag_is_published_and_the_outage_logged_once()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var changing = FastTags(client, 3);
        // Two tags that never change during the test.
        TestTag[] still =
        [
            new("Still1", client.TestAddress(RigFixture.LoadNode(902)), DataType.Int32),
            new("Still2", client.TestAddress(RigFixture.LoadNode(903)), DataType.Int32)
        ];
        TestTag[] tags = [.. changing, .. still];
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc22", Tags = tags };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForValuesAsync(consumer, tags);

        var downAt = DateTimeOffset.UtcNow;
        await rig.Proxies.SetEnabledAsync(RigFixture.RabbitMqProxy, false);
        try
        {
            await Eventually.NeverAsync(() => false, TimeSpan.FromSeconds(5), () => string.Empty);
        }
        finally
        {
            await rig.Proxies.SetEnabledAsync(RigFixture.RabbitMqProxy, true);
        }

        await Eventually.HoldsAsync(() => service.Logs.Entries.Any(e => e.Timestamp > downAt && e.Message.Contains(BrokerAvailable, StringComparison.Ordinal)),
            TimeSpan.FromSeconds(15), "the service is connected to the broker again");
        var recovered = service.Logs.Entries.First(e => e.Timestamp > downAt && e.Message.Contains(BrokerAvailable, StringComparison.Ordinal)).Timestamp;
        await Eventually.HoldsAsync(() => tags.All(t => consumer.Values.Any(v => v.TagId == t.Id && v.ReceivedAt >= recovered)),
            Eventually.DefaultDeadline, "the current value of every tag, also the ones that did not change");

        // FDS-OPC-20.8 counts the Error entries of the whole service, not only those of one component (owner decision).
        var outageErrors = service.Logs.Entries.Where(e => e.Level >= LogLevel.Error && e.Timestamp >= downAt && e.Timestamp <= recovered).ToList();
        foreach (var error in outageErrors)
        {
            output.WriteLine($"Outage error: {error.Category}: {error.Message}");
        }

        Assert.Single(outageErrors);
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-24")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-16.21")]
    public async Task Write_requests_are_received_again_within_30_s_after_a_broker_outage()
    {
        const int FirstValue = 24001;
        await using var client = await rig.ConnectTestClientAsync();
        var node = client.TestNode(RigFixture.LoadNode(904));
        await client.WriteAsync(node, new Variant(0));
        var tag = new TestTag("WriteAfterOutage", node.ToString()!, DataType.Int32, TagType.Output);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc24", Tags = [tag] };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, [tag.Id]);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected);
        var recorder = client.Subscribe(node);
        // The monitored item is created in the background: its initial value shows it watches before the first write.
        await Eventually.HoldsAsync(() => recorder.Values.Count > 0, Eventually.DefaultDeadline, "the recorder reports the initial value");

        await rig.Proxies.SetEnabledAsync(RigFixture.RabbitMqProxy, false);
        try
        {
            await Eventually.NeverAsync(() => false, TimeSpan.FromSeconds(5), () => string.Empty);
        }
        finally
        {
            await rig.Proxies.SetEnabledAsync(RigFixture.RabbitMqProxy, true);
        }

        // From the moment the link is enabled, one write request every 1 s, each with its own value and a fresh request timestamp.
        using var stopSending = new CancellationTokenSource();
        var sender = SendWriteEverySecondAsync(consumer, device.DeviceId, tag.Id, FirstValue, stopSending.Token);
        try
        {
            var took = await Eventually.HoldsAsync(() => recorder.Values.Any(v => v.AsBoxedObject() is int value && value >= FirstValue),
                TimeSpan.FromSeconds(30), "a write request sent after the broker link is enabled is applied on the server");
            output.WriteLine($"First write applied {took.TotalMilliseconds:F0} ms after the broker link was enabled.");
        }
        finally
        {
            await stopSending.CancelAsync();
            await sender;
        }
    }

    /// <summary>Sends a write request with value <paramref name="value"/>, <paramref name="value"/>+1, … every 1 s until cancelled.</summary>
    private static async Task SendWriteEverySecondAsync(BrokerConsumer consumer, Guid deviceId, Guid tagId, int value, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            do
            {
                _ = await consumer.SendWriteAsync(deviceId, tagId, value++, DateTimeOffset.UtcNow, cancellationToken);
            }
            while (await timer.WaitForNextTickAsync(cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Sending stops when the write is seen or the deadline has passed.
        }
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-23")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-15.9")]
    [Trait("Requirement", "FDS-OPC-15.10")]
    [Trait("Requirement", "FDS-OPC-15.11")]
    [Trait("Requirement", "FDS-OPC-15.12")]
    public async Task Full_value_queue_discards_the_oldest_values_with_one_Warning_at_the_start_and_one_with_the_count_at_the_end()
    {
        // A broker outage drops values before the queue (SDS-OPC-238), so slow broker acknowledgements fill it instead.
        await using var client = await rig.ConnectTestClientAsync();
        var nodes = Enumerable.Range(910, 5).Select(i => client.TestNode(RigFixture.LoadNode(i))).ToArray();
        var tags = nodes.Select((n, i) => new TestTag($"Busy{i}", n.ToString()!, DataType.Int32, ScanRate: 25)).ToArray();
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc23", Tags = tags };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output,
            options: new ServiceStartOptions { ValueQueueCapacity = 100 });
        await WaitForValuesAsync(consumer, tags);

        await rig.Proxies.AddToxicAsync(RigFixture.RabbitMqProxy, LatencyToxic, "latency", "downstream", new Dictionary<string, int> { ["latency"] = 10000 });
        var value = 0;
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
            var until = DateTime.UtcNow + TimeSpan.FromSeconds(6);
            while (DateTime.UtcNow < until && await timer.WaitForNextTickAsync())
            {
                value++;
                await client.WriteManyAsync(nodes.Select(n => (n, new DataValue(new Variant(value)))).ToArray());
            }
        }
        finally
        {
            await rig.Proxies.RemoveToxicAsync(RigFixture.RabbitMqProxy, LatencyToxic);
        }

        var last = value;
        await Eventually.HoldsAsync(() => tags.All(t => consumer.Values.Any(v => v.TagId == t.Id && v.Value.GetInt32() == last)),
            TimeSpan.FromSeconds(20), "the newest value of every tag is published");
        await Eventually.HoldsAsync(() => Overflow(service, "ended").Count >= 1, Eventually.DefaultDeadline, "the overflow end is logged");

        var started = Assert.Single(Overflow(service, "is full"));
        // FDS-OPC-15.10: the start names the device.
        Assert.Contains("Svc23", started.Message, StringComparison.Ordinal);
        Assert.Equal("Svc23", started.Properties["DeviceName"]);
        var ended = Assert.Single(Overflow(service, "ended"));
        Assert.True(Convert.ToInt64(ended.Properties["DroppedCount"], CultureInfo.InvariantCulture) > 0, "the end names the number of discarded values");
        Assert.Contains("Svc23", ended.Message, StringComparison.Ordinal);
        Assert.Empty(service.Logs.Entries.Where(e => e.Message.Contains("discard", StringComparison.OrdinalIgnoreCase)).Except(Overflow(service, "is full")).Except([ended]));
        // The oldest values were discarded: some early values of the burst never arrived, the newest ones did.
        Assert.Contains(Enumerable.Range(1, last), v => !consumer.Values.Any(r => r.TagId == tags[0].Id && r.Value.GetInt32() == v));
        // Only a queue that discards the oldest value keeps the next-to-last value, which a newest-dropping queue would discard.
        Assert.Contains(consumer.Values, r => r.TagId == tags[0].Id && r.Value.GetInt32() == last - 1);
    }

    private static List<CapturedLogEntry> Overflow(ServiceUnderTest service, string text)
        => service.Logs.Entries.Where(e => e.Level == LogLevel.Warning && e.Message.Contains("Value queue", StringComparison.Ordinal)
            && e.Message.Contains(text, StringComparison.Ordinal)).ToList();
}
