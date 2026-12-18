using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section M of the general integration test plan: Misconfigured and configuration load failures.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class MisconfiguredAndLoadFailureTests(RigFixture rig, ITestOutputHelper output)
{
    private const string InvalidConfiguration = "has an invalid configuration";
    private const string LoadFailed = "Loading the configuration of device";

    [Fact]
    [Trait("TestCase", "IT-SVC-08")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-17.8")]
    [Trait("Requirement", "FDS-OPC-19.2")]
    [Trait("Requirement", "FDS-OPC-19.3")]
    public async Task Invalid_settings_are_Misconfigured_without_a_session_and_retried_every_reconnect_period()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc08", PublishingInterval = 0 };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await WaitForStateAsync(consumer, DeviceState.Misconfigured);
        await Eventually.HoldsAsync(() => Times(service, InvalidConfiguration).Count >= 4, Eventually.DefaultDeadline, "4 validations");
        AssertApart(Times(service, InvalidConfiguration), ReconnectPeriod, TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(625));
        Assert.False(await HasSessionAsync(client, device, CancellationToken.None), "No session while Misconfigured");
        // The host keeps running: its state messages go on.
        var states = consumer.States.Count;
        await Eventually.HoldsAsync(() => consumer.States.Count > states + 1, Eventually.DefaultDeadline, "state messages go on");
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-09")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-17.18")]
    [Trait("Requirement", "FDS-OPC-17.21")]
    public async Task Valid_configuration_loaded_while_Misconfigured_enters_Connecting_then_Connected()
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc09", PublishingInterval = 0 };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Misconfigured);

        await service.RewriteConfigurationAsync(device with { PublishingInterval = 100 });
        var fixedAt = DateTimeOffset.UtcNow;

        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= fixedAt && c.New == DeviceState.Connecting),
            ReconnectPeriod + TimeSpan.FromMilliseconds(1250), "Connecting within 1 reconnect period (+ 1250 ms) after the fix");
        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= fixedAt && c.New == DeviceState.Connected),
            Eventually.DefaultDeadline, "then Connected");
        Assert.Equal(DeviceState.Misconfigured, service.StateChanges().Last(c => c.At < fixedAt).New);
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-10")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-17.19")]
    public async Task Valid_configuration_loaded_while_Misconfigured_and_stopped_enters_Stopped_without_a_session()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc10", PublishingInterval = 0 };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Misconfigured);
        var stopAt = DateTimeOffset.UtcNow;
        await consumer.SendCommandAsync(device.DeviceId, BrokerConsumer.StopDevice);
        // The service has taken the stop command, and the next load of the invalid settings is Misconfigured again.
        await Eventually.HoldsAsync(() => service.StateChanges().SkipWhile(c => c.At < stopAt || c.New != DeviceState.Stopped)
                .Any(c => c.New == DeviceState.Misconfigured),
            Eventually.DefaultDeadline, () => $"Stopped, then Misconfigured again; got [{string.Join(", ", service.StateChanges().Select(c => c.New))}]");

        await service.RewriteConfigurationAsync(device with { PublishingInterval = 100 });
        var fixedAt = DateTimeOffset.UtcNow;

        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= fixedAt && c.New == DeviceState.Stopped),
            Eventually.DefaultDeadline, "Stopped after the fix");
        await Eventually.NeverAsync(async ct => service.StateChanges().Any(c => c.At >= fixedAt && c.New is DeviceState.Connecting or DeviceState.Connected)
                || await HasSessionAsync(client, device, ct),
            ReconnectPeriod * 3, () => "a session or Connecting while stopped");
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-11")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-17.20")]
    public async Task Disabled_device_loaded_while_Misconfigured_enters_Stopped_without_a_session()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc11", PublishingInterval = 0 };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Misconfigured);

        await service.RewriteConfigurationAsync(device with { PublishingInterval = 100, IsEnabled = false });
        var fixedAt = DateTimeOffset.UtcNow;

        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= fixedAt && c.New == DeviceState.Stopped),
            Eventually.DefaultDeadline, "Stopped after the fix");
        await Eventually.NeverAsync(async ct => service.StateChanges().Any(c => c.At >= fixedAt && c.New is DeviceState.Connecting or DeviceState.Connected)
                || await HasSessionAsync(client, device, ct),
            ReconnectPeriod * 3, () => "a session or Connecting for a disabled device");
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-12")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-17.23")]
    [Trait("Requirement", "FDS-OPC-19.1")]
    [Trait("Requirement", "FDS-OPC-19.3")]
    public async Task Configuration_that_cannot_be_loaded_at_start_is_Faulted_and_retried_every_5000_ms_until_it_loads()
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc12" };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);
        await using var service = await ServiceUnderTest.StartAsync(rig, device with { IncludeDevice = false }, output);

        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.New == DeviceState.Faulted), Eventually.DefaultDeadline, "Faulted");
        await Eventually.HoldsAsync(() => Times(service, LoadFailed).Count >= 3, TimeSpan.FromSeconds(15), "3 load attempts");
        AssertApart(Times(service, LoadFailed), TimeSpan.FromMilliseconds(5000), TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(1250));

        // The host kept running all along: adding the Device section connects it.
        await service.RewriteConfigurationAsync(device);
        // The next load comes up to 5000 ms after the change, then the connect.
        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.New == DeviceState.Connected), TimeSpan.FromMilliseconds(6250) + Eventually.DefaultDeadline,
            "Connected after the Device section is added");
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-13")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-19.1")]
    public async Task Load_failure_after_a_loaded_configuration_is_retried_every_reconnect_period_of_that_configuration()
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc13", ReconnectPeriod = 1000 };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected);

        await service.RewriteConfigurationAsync(device with { IncludeDevice = false });
        await consumer.SendCommandAsync(device.DeviceId, BrokerConsumer.DeviceConfigurationChanged);

        await Eventually.HoldsAsync(() => Times(service, LoadFailed).Count >= 4, TimeSpan.FromSeconds(8), "4 load attempts");
        AssertApart(Times(service, LoadFailed), TimeSpan.FromMilliseconds(1000), TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(625));
    }

    /// <summary>Times of the Error entries whose message contains <paramref name="text"/>.</summary>
    private static List<DateTimeOffset> Times(ServiceUnderTest service, string text)
        => service.Logs.Entries.Where(e => e.Level == Microsoft.Extensions.Logging.LogLevel.Error && e.Message.Contains(text, StringComparison.Ordinal))
            .Select(e => e.Timestamp).ToList();

    /// <summary>Asserts consecutive <paramref name="times"/> are one <paramref name="period"/> apart, within the allowances.</summary>
    /// <remarks>
    /// A retry timer does not fire early, so <paramref name="early"/> stays tight and rules out a retry at another period.
    /// <paramref name="late"/> absorbs scheduling and load-duration jitter, and is less than the gap to the wrong period.
    /// </remarks>
    private static void AssertApart(List<DateTimeOffset> times, TimeSpan period, TimeSpan early, TimeSpan late)
    {
        for (var i = 1; i < times.Count; i++)
        {
            Assert.InRange(times[i] - times[i - 1], period - early, period + late);
        }
    }
}
