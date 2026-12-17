using System.Text.Json;
using Microsoft.Extensions.Logging;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// EUROMAP 77 namespace URI addressing (FDS-EMAP-01) against OPC PLC, whose test namespace is named by its URI.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class NamespaceUriAddressTests(RigFixture rig, ITestOutputHelper output)
{
    [Fact]
    [Trait("Requirement", "FDS-EMAP-01.1")]
    [Trait("Requirement", "FDS-EMAP-01.2")]
    [Trait("Requirement", "FDS-EMAP-01.3")]
    [Trait("Requirement", "FDS-EMAP-01.4")]
    [Trait("Requirement", "FDS-EMAP-01.5")]
    [Trait("Requirement", "SDS-EMAP-13")]
    [Trait("Requirement", "SDS-EMAP-14")]
    [Trait("Requirement", "SDS-EMAP-15")]
    [Trait("Requirement", "SDS-EMAP-16")]
    [Trait("Requirement", "SDS-EMAP-17")]
    public async Task Namespace_uri_tag_publishes_values_and_an_unknown_uri_is_published_Bad_and_logged()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var byUri = new TestTag("ByUri", $"nsu={OpcUaTestClient.TestNamespaceUri};s=FastUInt1", DataType.Double);
        var unknown = new TestTag("UnknownUri", "nsu=urn:scada-test:not-on-server;s=FastUInt2", DataType.Double);
        var byIndex = FastTags(client, 3)[2];
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "ItEmap01", Tags = [byUri, unknown, byIndex] };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, device.Tags.Select(t => t.Id));

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await Eventually.HoldsAsync(() => consumer.Values.Any(v => v.TagId == unknown.Id), Eventually.DefaultDeadline, "UnknownUri is published");
        var bad = consumer.Values.First(v => v.TagId == unknown.Id);
        Assert.Equal(Quality.Bad, bad.Quality);
        Assert.Equal(JsonValueKind.Null, bad.Value.ValueKind);
        Assert.Contains(service.Logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains(unknown.Name, StringComparison.Ordinal)
            && e.Message.Contains(unknown.Address, StringComparison.Ordinal));
        await WaitForValuesAsync(consumer, [byUri, byIndex]);
        await WaitForStateAsync(consumer, DeviceState.Connected);
    }
}
