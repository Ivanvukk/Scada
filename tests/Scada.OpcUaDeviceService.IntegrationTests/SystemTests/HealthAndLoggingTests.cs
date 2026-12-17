using System.Net;
using Microsoft.Extensions.Logging;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section J of the OPC UA integration test plan: health and logging.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class HealthAndLoggingTests(RigFixture rig, ITestOutputHelper output)
{
    private const string LivePath = "/health/live";
    private const string ReadyPath = "/health/ready";

    /// <summary>OpenTelemetry resource attribute that names the device on every exported log record.</summary>
    private const string DeviceIdAttribute = "scada.device.id";

    [Fact]
    [Trait("TestCase", "IT-OPC-90")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-20.4")]
    [Trait("Requirement", "FDS-OPC-20.5")]
    public async Task Ready_is_healthy_only_while_Connected_and_live_is_healthy_throughout()
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It90" };
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        using var http = new HttpClient { BaseAddress = service.BaseAddress };
        var samples = new List<(DeviceState State, HttpStatusCode Ready, HttpStatusCode Live)>();
        using var polling = new CancellationTokenSource();
        var poller = PollAsync(service, http, samples, polling.Token);

        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.New == DeviceState.Connected), Eventually.DefaultDeadline, "Connected");
        var lostFrom = DateTimeOffset.UtcNow;
        await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, false);
        try
        {
            await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= lostFrom && c.New == DeviceState.Connecting),
                Eventually.DefaultDeadline, "Connecting after the loss");
            // Some samples while Connecting.
            await Eventually.HoldsAsync(() => SamplesIn(samples, DeviceState.Connecting) >= 5, Eventually.DefaultDeadline, "samples while Connecting");
        }
        finally
        {
            await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, true);
        }

        var restoredAt = DateTimeOffset.UtcNow;
        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= restoredAt && c.New == DeviceState.Connected),
            Eventually.DefaultDeadline, "Connected again");
        var connectedSamples = SamplesIn(samples, DeviceState.Connected);
        await Eventually.HoldsAsync(() => SamplesIn(samples, DeviceState.Connected) >= connectedSamples + 5, Eventually.DefaultDeadline,
            "samples while Connected again");
        await polling.CancelAsync();
        await poller;

        (DeviceState State, HttpStatusCode Ready, HttpStatusCode Live)[] taken;
        lock (samples)
        {
            taken = [.. samples];
        }

        Assert.All(taken, s => Assert.Equal(HttpStatusCode.OK, s.Live));
        Assert.All(taken, s => Assert.Equal(s.State == DeviceState.Connected ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable, s.Ready));
        Assert.Contains(taken, s => s.State == DeviceState.Connected);
        Assert.Contains(taken, s => s.State == DeviceState.Connecting);
    }

    private static int SamplesIn(List<(DeviceState State, HttpStatusCode Ready, HttpStatusCode Live)> samples, DeviceState state)
    {
        lock (samples)
        {
            return samples.Count(s => s.State == state);
        }
    }

    /// <summary>
    /// Calls both endpoints every 50 ms. A sample is kept only when the logged device state is the same before and after the calls,
    /// so a state change during the calls cannot be blamed on the endpoint.
    /// </summary>
    private static async Task PollAsync(ServiceUnderTest service, HttpClient http,
        List<(DeviceState State, HttpStatusCode Ready, HttpStatusCode Live)> samples, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var before = service.StateChanges();
                using var ready = await http.GetAsync(ReadyPath, cancellationToken);
                using var live = await http.GetAsync(LivePath, cancellationToken);
                var after = service.StateChanges();
                if (before.Count > 0 && before.Count == after.Count)
                {
                    lock (samples)
                    {
                        samples.Add((after[^1].New, ready.StatusCode, live.StatusCode));
                    }
                }

                await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Polling ends with the test.
        }
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-91")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-20.3")]
    [Trait("Requirement", "FDS-OPC-20.7")]
    public async Task Stack_logs_only_Warning_or_higher_and_every_exported_log_record_names_the_device()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = FastTags(client, 5);
        // The stack log level comes from the shipped appsettings.json, not from the test.
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It91", Tags = tags, OpcUaLogLevel = null };
        var exported = new OtelLogCapture();
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));
        await using (var service = await ServiceUnderTest.StartAsync(rig, device, output,
            options: new ServiceStartOptions { LoadShippedAppSettings = true, ConfigureBuilder = exported.AddTo }))
        {
            await WaitForStateAsync(consumer, DeviceState.Connected);
            await WaitForValuesAsync(consumer, tags);

            // The steps of IT-OPC-04: the proxy is down for 3 s, then up again.
            var lostFrom = DateTimeOffset.UtcNow;
            await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, false);
            try
            {
                await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= lostFrom && c.New == DeviceState.Connecting),
                    TimeSpan.FromSeconds(3), "Connecting after the loss");
                await Eventually.NeverAsync(() => false, TimeSpan.FromSeconds(3) - (DateTimeOffset.UtcNow - lostFrom), () => string.Empty);
            }
            finally
            {
                await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, true);
            }

            var restoredAt = DateTimeOffset.UtcNow;
            await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= restoredAt && c.New == DeviceState.Connected),
                Eventually.DefaultDeadline, "Connected again");

            var stack = service.Logs.Entries.Where(e => e.Category.StartsWith("Opc.Ua", StringComparison.Ordinal)).ToList();
            Assert.All(stack, e => Assert.True(e.Level >= LogLevel.Warning, $"Stack entry at {e.Level}: {e.Message}"));
        }

        // Every record the service exports carries the device id (the export is flushed when the host is disposed).
        var records = exported.Records;
        Assert.NotEmpty(records);
        Assert.All(records, r => Assert.Equal(device.DeviceId.ToString(), r.Resource.GetValueOrDefault(DeviceIdAttribute)?.ToString(),
            StringComparer.OrdinalIgnoreCase));
    }
}
