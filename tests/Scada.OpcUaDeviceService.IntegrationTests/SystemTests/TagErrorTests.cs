using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section E of the OPC UA integration test plan: tag errors.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class TagErrorTests(RigFixture rig, ITestOutputHelper output)
{
    /// <summary>How far the Bad timestamp may lie from the time the test saw the message: the detection time.</summary>
    /// <remarks>Still rules out a missing, default, or future timestamp.</remarks>
    private static readonly TimeSpan DetectionTolerance = TimeSpan.FromSeconds(5);

    [Fact]
    [Trait("TestCase", "IT-OPC-40")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-11.1")]
    [Trait("Requirement", "FDS-OPC-11.2")]
    [Trait("Requirement", "FDS-OPC-11.3")]
    public async Task Invalid_NodeId_is_published_Bad_logged_and_the_other_tags_keep_publishing()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var valid = FastTags(client, 3);
        var invalid = new TestTag("BadAddress", "ns=2;x=bad", DataType.Double);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It40", Tags = [.. valid, invalid] };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, device.Tags.Select(t => t.Id));

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await ExpectBadAtDetectionAsync(consumer, invalid);
        Assert.Contains(service.Logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains(invalid.Name, StringComparison.Ordinal));
        // The valid tags keep publishing: each publishes again after the invalid one was reported.
        var skip = consumer.Values.Count;
        await Eventually.HoldsAsync(() => valid.All(t => consumer.Values.Skip(skip).Any(v => v.TagId == t.Id && v.Quality == Quality.Good)),
            Eventually.DefaultDeadline, "the 3 valid tags keep publishing Good values");
        await WaitForStateAsync(consumer, DeviceState.Connected);
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-41")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-11.4")]
    [Trait("Requirement", "FDS-OPC-11.5")]
    public async Task Unknown_node_is_published_Bad_and_logged_with_BadNodeIdUnknown()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var unknown = new TestTag("Unknown", client.TestAddress("DoesNotExist"), DataType.Double);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It41", Tags = [unknown] };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, [unknown.Id]);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await ExpectBadAtDetectionAsync(consumer, unknown);
        await Eventually.HoldsAsync(() => service.Logs.Entries.Any(e => e.Level == LogLevel.Error
                && e.Message.Contains(unknown.Name, StringComparison.Ordinal) && e.Message.Contains("BadNodeIdUnknown", StringComparison.Ordinal)),
            Eventually.DefaultDeadline, "an Error entry names the tag and BadNodeIdUnknown");
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-42")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-11.6")]
    [Trait("Requirement", "FDS-OPC-11.7")]
    [Trait("Requirement", "FDS-OPC-02.9")]
    [Trait("Requirement", "FDS-OPC-02.10")]
    [Trait("Requirement", "FDS-OPC-02.11")]
    [Trait("Requirement", "FDS-OPC-14.4")]
    [Trait("Requirement", "FDS-OPC-14.5")]
    public async Task Invalid_tag_settings_are_published_Bad_not_monitored_and_the_device_still_connects()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var valid = FastTags(client, 5)[4];
        TestTag[] invalid =
        [
            new("ScanRateZero", client.TestAddress("FastUInt1"), DataType.Double, ScanRate: 0),
            new("NegativeDeadband", client.TestAddress("FastUInt2"), DataType.Double, Deadband: -1),
            new TestTag("EqualRawRange", client.TestAddress("FastUInt3"), DataType.Double) { RawMin = 5, RawMax = 5, ScaledMin = 0, ScaledMax = 100 },
            new TestTag("RawRangeOnly", client.TestAddress("FastUInt4"), DataType.Double) { RawMin = 0, RawMax = 100 }
        ];
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It42", Tags = [.. invalid, valid] };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, device.Tags.Select(t => t.Id));

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        foreach (var tag in invalid)
        {
            await ExpectBadAtDetectionAsync(consumer, tag);
        }

        await WaitForValuesAsync(consumer, [valid]);
        await WaitForStateAsync(consumer, DeviceState.Connected);
        // Not monitored: the fast nodes change every 1 s, yet an invalid tag publishes nothing but its one Bad message.
        await Eventually.NeverAsync(() => invalid.Any(tag => consumer.Values.Any(v => v.TagId == tag.Id && v.Quality != Quality.Bad)),
            TimeSpan.FromSeconds(2), () => "an invalid tag publishes a value that is not Bad");
        var session = await WaitForSessionAsync(client, device);
        var subscription = Assert.Single(await client.SubscriptionsOfAsync(session.SessionId));
        Assert.Equal(1u, subscription.MonitoredItemCount);
    }

    /// <summary>Waits for a Bad message of <paramref name="tag"/> with no value and a timestamp near the time it was seen.</summary>
    private static async Task ExpectBadAtDetectionAsync(BrokerConsumer consumer, TestTag tag)
    {
        await Eventually.HoldsAsync(() => consumer.Values.Any(v => v.TagId == tag.Id), Eventually.DefaultDeadline, $"{tag.Name} is published");
        var bad = consumer.Values.First(v => v.TagId == tag.Id);
        Assert.Equal(Quality.Bad, bad.Quality);
        Assert.Equal(JsonValueKind.Null, bad.Value.ValueKind);
        var timestamp = DateTimeOffset.Parse(bad.Timestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        Assert.InRange(timestamp, bad.ReceivedAt - DetectionTolerance, bad.ReceivedAt);
    }
}
