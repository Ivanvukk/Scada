using Microsoft.Extensions.Logging;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section P of the general integration test plan: logging and metrics.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class LoggingAndMetricsTests(RigFixture rig, ITestOutputHelper output)
{
    // Instrument names of the service meter, written out so a renamed instrument fails here.
    private const string DeviceStateMetric = "scada.opcua.device.state";
    private const string ValuesPublishedMetric = "scada.opcua.values.published";
    private const string PublishLatencyMetric = "scada.opcua.publish.latency";
    private const string ErrorsMetric = "scada.opcua.errors";

    [Fact]
    [Trait("TestCase", "IT-SVC-25")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-20.2")]
    public async Task Every_error_is_a_structured_log_entry_with_a_template_and_the_device_name()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var errors = new List<CapturedLogEntry>();

        // The steps of IT-SVC-08: invalid settings.
        var invalid = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc25Invalid", PublishingInterval = 0 };
        await using (var service = await ServiceUnderTest.StartAsync(rig, invalid, output))
        {
            await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.New == DeviceState.Misconfigured), Eventually.DefaultDeadline, "Misconfigured");
            errors.AddRange(ServiceErrors(service));
        }

        // The steps of IT-OPC-41: an unknown node.
        var unknown = new TestTag("Unknown", client.TestAddress("DoesNotExist"), DataType.Double);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc25Unknown", Tags = [unknown] };
        await using (var service = await ServiceUnderTest.StartAsync(rig, device, output))
        {
            await Eventually.HoldsAsync(() => service.Logs.Entries.Any(e => e.Message.Contains("BadNodeIdUnknown", StringComparison.Ordinal)),
                Eventually.DefaultDeadline, "the unknown node is logged");
            errors.AddRange(ServiceErrors(service));
        }

        Assert.NotEmpty(errors);
        Assert.All(errors, e =>
        {
            Assert.True(e.Properties.ContainsKey("{OriginalFormat}"), $"No message template: {e.Message}");
            Assert.True(e.Properties.TryGetValue("DeviceName", out var name) && name is string { Length: > 0 }, $"No device name: {e.Message}");
        });
    }

    /// <summary>Error entries the service writes itself (the SDK's own entries are covered by FDS-OPC-20.3).</summary>
    private static IEnumerable<CapturedLogEntry> ServiceErrors(ServiceUnderTest service)
        => service.Logs.Entries.Where(e => e.Level >= LogLevel.Error && e.Category.StartsWith("Scada.", StringComparison.Ordinal));

    [Fact]
    [Trait("TestCase", "IT-SVC-26")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-21.1")]
    [Trait("Requirement", "FDS-OPC-21.2")]
    [Trait("Requirement", "FDS-OPC-21.3")]
    [Trait("Requirement", "FDS-OPC-21.4")]
    public async Task Device_state_published_values_publish_latency_and_errors_are_exported_as_metrics()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = FastTags(client, 3);
        var unknown = new TestTag("Unknown", client.TestAddress("DoesNotExist"), DataType.Double);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc26", Tags = tags };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, [.. tags.Select(t => t.Id), unknown.Id]);
        var service = await ServiceUnderTest.StartAsync(rig, device, output);
        try
        {
            await WaitForStateAsync(consumer, DeviceState.Connected);
            await WaitForValuesAsync(consumer, tags);
            await Eventually.NeverAsync(() => false, TimeSpan.FromSeconds(5), () => string.Empty);

            service.Metrics.Collect();
            Assert.Equal((int)DeviceState.Connected, Last(service, DeviceStateMetric));

            // One error: a tag on an unknown node.
            await service.RewriteConfigurationAsync(device with { Tags = [.. tags, unknown] });
            await consumer.SendCommandAsync(device.DeviceId, BrokerConsumer.TagConfigurationChanged);
            await Eventually.HoldsAsync(() => service.Metrics.Measurements.Any(m => m.Instrument == ErrorsMetric), Eventually.DefaultDeadline,
                "the error count rises");

            await service.StopAsync(service.ShutdownTimeout);
        }
        finally
        {
            await service.DisposeAsync();
        }

        // Every confirmed message has arrived once the host is down; the counter counts what the broker confirmed.
        var received = consumer.Values.Count;
        await Eventually.NeverAsync(() => consumer.Values.Count != received, TimeSpan.FromSeconds(1), () => "messages still arriving");
        var measurements = service.Metrics.Measurements;
        Assert.Equal(consumer.Values.Count, (int)measurements.Where(m => m.Instrument == ValuesPublishedMetric).Sum(m => m.Value));
        Assert.Contains(measurements, m => m.Instrument == PublishLatencyMetric && m.Value >= 0);
        Assert.True(measurements.Where(m => m.Instrument == ErrorsMetric).Sum(m => m.Value) >= 1, "error count ≥ 1");
    }

    private static double Last(ServiceUnderTest service, string instrument)
        => service.Metrics.Measurements.Last(m => m.Instrument == instrument).Value;
}
