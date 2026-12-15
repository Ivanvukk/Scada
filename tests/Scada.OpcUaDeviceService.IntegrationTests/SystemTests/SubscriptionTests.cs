using System.Text.Json;
using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;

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
