using System.Text.Json;
using Microsoft.Extensions.Logging;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section D of the OPC UA integration test plan: subscription and monitored items.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class SubscriptionTests(RigFixture rig, ITestOutputHelper output)
{
    [Fact]
    [Trait("TestCase", "IT-OPC-30")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-10.1")]
    [Trait("Requirement", "FDS-OPC-10.7")]
    [Trait("Requirement", "FDS-OPC-01.5")]
    public async Task All_active_tags_are_monitored_through_one_subscription_and_inactive_tags_are_not()
    {
        await using var client = await rig.ConnectTestClientAsync();
        // Each tag reads its own Int32-compatible node, so a value proves which address a tag is monitored at.
        TestTag Tag(string node, DataType dataType, TagType tagType = TagType.Input, bool isEnabled = true)
            => new(node, client.TestAddress(node), dataType, tagType, isEnabled);
        TestTag[] active =
        [
            Tag("Scalar.SByte", DataType.Int32),
            Tag("Scalar.Byte", DataType.Int32),
            Tag("Scalar.Int16", DataType.Int32),
            Tag("Scalar.UInt16", DataType.Int32),
            Tag("Scalar.Int32", DataType.Int32, TagType.Output),
            Tag("Scalar.UInt32", DataType.Int32),
            Tag("Scalar.Int64", DataType.Int32),
            Tag("Scalar.UInt64", DataType.Int32)
        ];
        var disabled = Tag("Scalar.Double", DataType.Int32, isEnabled: false);
        var notActive = Tag("Scalar.Float", DataType.Int32, TagType.Calculated);
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = rig.ServiceEndpointUrl,
            DeviceName = "It30",
            Tags = [.. active, disabled, notActive]
        };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, device.Tags.Select(t => t.Id));

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await Eventually.HoldsAsync(() => active.All(tag => consumer.Values.Any(v => v.TagId == tag.Id)), Eventually.DefaultDeadline,
            "every active tag publishes its first value");

        // A distinct value per node: each active tag must publish the value of its own address.
        var expected = new Dictionary<Guid, int>();
        for (var i = 0; i < device.Tags.Count; i++)
        {
            var tag = device.Tags[i];
            var value = 100 + i;
            expected[tag.Id] = value;
            await client.WriteAsync(client.TestNode(tag.Name), ToNodeType(tag.Name, value));
        }

        await Eventually.HoldsAsync(
            () => active.All(tag => consumer.Values.Any(v => v.TagId == tag.Id && v.Value.ValueKind == JsonValueKind.Number && v.Value.GetInt32() == expected[tag.Id])),
            Eventually.DefaultDeadline, "every active tag publishes the value written to its address");
        Assert.DoesNotContain(consumer.Values, v => v.TagId == disabled.Id);
        Assert.DoesNotContain(consumer.Values, v => v.TagId == notActive.Id);

        var session = await client.SessionNamedAsync("Scada.It30");
        Assert.NotNull(session);
        var subscription = Assert.Single(await client.SubscriptionDiagnosticsAsync(), s => s.SessionId == session.SessionId);
        Assert.Equal(8u, subscription.MonitoredItemCount);
    }

    [Fact(Skip = "Product defect, raised to FDS/SDS (FDS-OPC-10.4, SDS-OPC-69): after an SDK session reconnect the subscription is kept and OPC PLC sends no value for an unchanged node, so the tag published Bad at Reconnecting stays Bad.")]
    [Trait("TestCase", "IT-OPC-34")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-10.4")]
    public async Task First_value_after_connect_and_after_reconnect_is_published_regardless_of_deadband()
    {
        await using var client = await rig.ConnectTestClientAsync();
        await client.WriteAsync(client.TestNode("Scalar.Double"), new Variant(5.0));
        var tag = new TestTag("Double", client.TestAddress("Scalar.Double"), DataType.Double, Deadband: 100);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It34", Tags = [tag] };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, [tag.Id]);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await Eventually.HoldsAsync(() => consumer.Values.Any(IsFive), Eventually.DefaultDeadline, "value 5 is published after the connect");

        var lostAt = DateTimeOffset.UtcNow;
        await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, false);
        try
        {
            await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= lostAt && c.New is DeviceState.Reconnecting or DeviceState.Faulted),
                Eventually.DefaultDeadline, "the connection loss is noticed");
        }
        finally
        {
            await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, true);
        }

        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= lostAt && c.New == DeviceState.Connected), Eventually.DefaultDeadline,
            "Connected again");
        var reconnectedAt = service.StateChanges().Last(c => c.New == DeviceState.Connected).At;
        // The node still holds 5, so only the deadband-free first value after the reconnect can publish it again.
        await Eventually.HoldsAsync(() => consumer.Values.Any(v => v.ReceivedAt >= lostAt && IsFive(v)), Eventually.DefaultDeadline,
            () => $"value 5 is published again after the reconnect at {reconnectedAt:O}");
    }

    private static bool IsFive(ReceivedValue value)
        => value.Quality == Quality.Good && value.Value.ValueKind == JsonValueKind.Number && value.Value.GetDouble() == 5.0;

    [Fact]
    [Trait("TestCase", "IT-OPC-36")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-22.7")]
    public async Task Slow_publishing_interval_and_scan_rate_are_warned_with_the_device_and_tag_name()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tag = new TestTag("SlowTag36", client.TestAddress("Scalar.Double"), DataType.Double, ScanRate: 600);
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = rig.ServiceEndpointUrl,
            DeviceName = "It36",
            PublishingInterval = 1000,
            Tags = [tag],
            // Validation needs a silence limit above 2 publishing intervals.
            SilenceLimit = 2500
        };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, [tag.Id]);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await WaitForStateAsync(consumer, DeviceState.Connected);
        Assert.Contains(service.Logs.Entries, e => e.Level == LogLevel.Warning
            && e.Message.Contains("It36", StringComparison.Ordinal) && e.Message.Contains("1000", StringComparison.Ordinal));
        Assert.Contains(service.Logs.Entries, e => e.Level == LogLevel.Warning
            && e.Message.Contains("SlowTag36", StringComparison.Ordinal) && e.Message.Contains("600", StringComparison.Ordinal));
    }

    private static Variant ToNodeType(string node, int value) => node switch
    {
        "Scalar.SByte" => new Variant((sbyte)value),
        "Scalar.Byte" => new Variant((byte)value),
        "Scalar.Int16" => new Variant((short)value),
        "Scalar.UInt16" => new Variant((ushort)value),
        "Scalar.Int32" => new Variant(value),
        "Scalar.UInt32" => new Variant((uint)value),
        "Scalar.Int64" => new Variant((long)value),
        "Scalar.UInt64" => new Variant((ulong)value),
        "Scalar.Float" => new Variant((float)value),
        "Scalar.Double" => new Variant((double)value),
        _ => throw new ArgumentOutOfRangeException(nameof(node), node, null)
    };
}
