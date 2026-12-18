using System.Globalization;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section H of the OPC UA integration test plan: server silence.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class ServerSilenceTests(RigFixture rig, ITestOutputHelper output)
{
    private const string SilenceToxic = "silence";

    /// <summary>Silence limit of the standard device settings.</summary>
    private static readonly TimeSpan SilenceLimit = TimeSpan.FromMilliseconds(1500);

    /// <summary>Time after the silence limit for the watchdog tick and the state change to show.</summary>
    /// <remarks>Still rules out a loss found only by the session timeout (10000 ms in the rig).</remarks>
    private static readonly TimeSpan DetectionAllowance = TimeSpan.FromMilliseconds(1250);

    /// <summary>The last server contact may lie up to 1 keep-alive interval (1000 ms, FDS-OPC-23.9) and this jitter before the silence.</summary>
    private static readonly TimeSpan LastContactWindow = TimeSpan.FromMilliseconds(1000) + TimeSpan.FromMilliseconds(500);

    [Fact]
    [Trait("TestCase", "IT-OPC-70")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-23.7")]
    [Trait("Requirement", "FDS-OPC-17.26")]
    [Trait("Requirement", "FDS-OPC-12.6")]
    [Trait("Requirement", "FDS-OPC-12.7")]
    public async Task Silent_server_is_treated_as_lost_after_the_silence_limit_and_a_new_session_follows()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = FastTags(client, 5);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It70", Tags = tags };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected);
        await WaitForValuesAsync(consumer, tags);

        var skip = consumer.Values.Count;
        var silentFrom = DateTimeOffset.UtcNow;
        // Downstream: nothing from the server reaches the service, while the connection stays open.
        await rig.Proxies.AddToxicAsync(rig.OpcPlc.ProxyName, SilenceToxic, "timeout", "downstream", new Dictionary<string, int> { ["timeout"] = 0 });
        var silentAt = DateTimeOffset.UtcNow;
        try
        {
            // Lost after the silence limit (+ allowance), and Connecting, not Faulted (FDS-OPC-17.26).
            await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= silentFrom && c.New == DeviceState.Connecting),
                SilenceLimit + DetectionAllowance, "the connection is treated as lost within the silence limit + allowance");
            await Eventually.HoldsAsync(() => tags.All(t => consumer.Values.Skip(skip).Any(v => v.TagId == t.Id && v.Quality == Quality.Bad)),
                TimeSpan.FromSeconds(3), "every tag is published Bad within 3 s after the loss");
            var lostAt = service.StateChanges().First(c => c.At >= silentFrom && c.New == DeviceState.Connecting).At;
            foreach (var tag in tags)
            {
                var bad = consumer.Values.Skip(skip).First(v => v.TagId == tag.Id && v.Quality == Quality.Bad);
                var timestamp = DateTimeOffset.Parse(bad.Timestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
                // The last server contact: at or before the silence began. Still rules out the detection time and a stale contact.
                Assert.InRange(timestamp, silentFrom - LastContactWindow, silentAt);
                // The loss is detected no earlier than the silence limit after the last server contact.
                Assert.True(lostAt - timestamp >= SilenceLimit,
                    $"loss at {lostAt:O} is at least the silence limit {SilenceLimit.TotalMilliseconds} ms after the last contact {timestamp:O}");
            }
        }
        finally
        {
            await rig.Proxies.RemoveToxicAsync(rig.OpcPlc.ProxyName, SilenceToxic);
        }

        var restoredAt = DateTimeOffset.UtcNow;
        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= restoredAt && c.New == DeviceState.Connected),
            TimeSpan.FromSeconds(10), "a new session after the toxic is removed");
        Assert.DoesNotContain(service.StateChanges(), c => c.At >= silentFrom && c.New == DeviceState.Faulted);
        await Eventually.HoldsAsync(async ct => await client.CountSessionsNamedAsync($"Scada.{device.DeviceName}", ct) >= 1,
            Eventually.DefaultDeadline, "OPC PLC lists the new session");
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-71")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-23.7")]
    [Trait("Requirement", "FDS-OPC-23.9")]
    public async Task Quiet_tags_are_not_silence_because_keep_alives_arrive()
    {
        await using var client = await rig.ConnectTestClientAsync();
        await client.WriteAsync(client.TestNode("Scalar.Double"), new Variant(7.0));
        var tag = new TestTag("Quiet", client.TestAddress("Scalar.Double"), DataType.Double);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It71", Tags = [tag] };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, [tag.Id]);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected);
        await WaitForValuesAsync(consumer, [tag]);

        var changes = service.StateChanges().Count;
        var values = consumer.Values.Count;
        await Eventually.NeverAsync(() => service.StateChanges().Count > changes, TimeSpan.FromSeconds(10),
            () => $"a state change while the value is quiet: [{string.Join(", ", service.StateChanges().Skip(changes).Select(c => c.New))}]");
        Assert.Equal(values, consumer.Values.Count);
    }
}
