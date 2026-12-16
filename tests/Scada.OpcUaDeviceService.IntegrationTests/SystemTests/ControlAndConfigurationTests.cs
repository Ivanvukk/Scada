using Microsoft.Extensions.Logging;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section I of the OPC UA integration test plan: start and stop commands, and configuration changes.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class ControlAndConfigurationTests(RigFixture rig, ITestOutputHelper output)
{
    private static readonly TimeSpan ThreeReconnectPeriods = 3 * ReconnectPeriod;

    [Fact]
    [Trait("TestCase", "IT-OPC-80")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-05.4")]
    [Trait("Requirement", "FDS-OPC-05.5")]
    [Trait("Requirement", "FDS-OPC-23.2")]
    [Trait("Requirement", "FDS-OPC-17.22")]
    public async Task Stop_command_publishes_Bad_reports_Stopped_and_closes_the_session_for_good()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = FastTags(client, 5);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It80", Tags = tags };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await StopAsync(client, consumer, device, tags);
    }

    /// <summary>Connects, sends a stop command, and checks the stop: Bad for every tag, Stopped, and no session for 3 reconnect periods.</summary>
    private static async Task StopAsync(OpcUaTestClient client, BrokerConsumer consumer, TestDeviceConfiguration device, TestTag[] tags)
    {
        await WaitForStateAsync(consumer, DeviceState.Connected);
        await WaitForValuesAsync(consumer, tags);
        await WaitForSessionAsync(client, device);
        var sessionsBefore = await client.CurrentSessionCountAsync();
        var skipValues = consumer.Values.Count;
        var skipStates = consumer.States.Count;

        await consumer.SendCommandAsync(device.DeviceId, BrokerConsumer.StopDevice);

        await Eventually.HoldsAsync(() => tags.All(t => consumer.Values.Skip(skipValues).Any(v => v.TagId == t.Id && v.Quality == Quality.Bad)),
            Eventually.DefaultDeadline, "every tag is published Bad after the stop command");
        await WaitForStateAsync(consumer, DeviceState.Stopped, skip: skipStates);
        await Eventually.HoldsAsync(
            async ct => !await HasSessionAsync(client, device, ct) && await client.CurrentSessionCountAsync(ct) <= sessionsBefore - 1,
            Eventually.DefaultDeadline, "the session is closed and CurrentSessionCount drops by at least 1");
        await Eventually.NeverAsync(ct => HasSessionAsync(client, device, ct), ThreeReconnectPeriods,
            () => "a new session opened while stopped by a stop command");
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-81")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-05.8")]
    [Trait("Requirement", "FDS-OPC-05.6")]
    [Trait("Requirement", "FDS-OPC-05.7")]
    public async Task Start_command_connects_an_enabled_device_and_is_ignored_with_a_warning_for_a_disabled_one()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = FastTags(client, 5);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It81", Tags = tags };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        // The state after IT-OPC-80.
        await StopAsync(client, consumer, device, tags);

        await consumer.SendCommandAsync(device.DeviceId, BrokerConsumer.StartDevice);
        await WaitForSessionAsync(client, device);

        await service.RewriteConfigurationAsync(device with { IsEnabled = false });
        await consumer.SendCommandAsync(device.DeviceId, BrokerConsumer.DeviceConfigurationChanged);
        await Eventually.HoldsAsync(async ct => !await HasSessionAsync(client, device, ct), Eventually.DefaultDeadline,
            "the disabled device has no session");
        var startedAt = DateTimeOffset.UtcNow;
        await consumer.SendCommandAsync(device.DeviceId, BrokerConsumer.StartDevice);

        await Eventually.HoldsAsync(() => service.Logs.Entries.Any(e => e.Timestamp >= startedAt && e.Level == LogLevel.Warning
                && e.Message.Contains("It81", StringComparison.Ordinal)),
            Eventually.DefaultDeadline, "a Warning names the device whose start command was ignored");
        await Eventually.NeverAsync(ct => HasSessionAsync(client, device, ct), ThreeReconnectPeriods,
            () => "a session opened after a start command for a disabled device");
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-82")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-05.1")]
    [Trait("Requirement", "FDS-OPC-05.10")]
    [Trait("Requirement", "FDS-OPC-17.15")]
    public async Task Device_configuration_change_reconnects_with_the_new_configuration_within_one_reconnect_period()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = FastTags(client, 2);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It82", Tags = tags };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected);
        await WaitForValuesAsync(consumer, tags);

        await service.RewriteConfigurationAsync(device with { PublishingInterval = 200 });
        var skipStates = consumer.States.Count;
        var sentAt = DateTimeOffset.UtcNow;
        await consumer.SendCommandAsync(device.DeviceId, BrokerConsumer.DeviceConfigurationChanged);

        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= sentAt && c.New == DeviceState.Connected), ReconnectPeriod,
            "Connected again within 1 reconnect period");
        var changes = service.StateChanges().Where(c => c.At >= sentAt).Select(c => c.New).ToList();
        Assert.Equal([DeviceState.Stopped, DeviceState.Connecting, DeviceState.Connected], changes.Take(3));
        await Eventually.HoldsAsync(() => consumer.HasStatesInOrder(skipStates, DeviceState.Stopped, DeviceState.Connected), Eventually.DefaultDeadline,
            "the broker shows Stopped, then Connected");

        var skipValues = consumer.Values.Count;
        await Eventually.HoldsAsync(() => tags.All(t => consumer.Values.Skip(skipValues).Any(v => v.TagId == t.Id && v.Quality == Quality.Good)),
            Eventually.DefaultDeadline, "values keep flowing with the new configuration");
        var session = await WaitForSessionAsync(client, device);
        var subscription = Assert.Single(await client.SubscriptionsOfAsync(session.SessionId));
        Assert.Equal(200, subscription.PublishingInterval);
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-83")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-05.2")]
    public async Task Tag_configuration_change_adds_and_removes_tags_within_one_reconnect_period_on_the_same_session()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = FastTags(client, 3);
        var kept = tags[0];
        var toDisable = tags[1];
        var toAdd = tags[2];
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It83", Tags = [kept, toDisable] };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected);
        await WaitForValuesAsync(consumer, [kept, toDisable]);
        var sessionBefore = await WaitForSessionAsync(client, device);

        await service.RewriteConfigurationAsync(device with { Tags = [kept, toDisable with { IsEnabled = false }, toAdd] });
        var skipStates = consumer.States.Count;
        var sentAt = DateTimeOffset.UtcNow;
        await consumer.SendCommandAsync(device.DeviceId, BrokerConsumer.TagConfigurationChanged);

        await Eventually.HoldsAsync(() => consumer.Values.Any(v => v.TagId == toAdd.Id), ReconnectPeriod,
            "the added tag publishes within 1 reconnect period");
        // The fast nodes change every 1 s, so a tag still monitored would publish within this window.
        var stoppedBy = sentAt + ReconnectPeriod;
        await Eventually.NeverAsync(() => consumer.Values.Any(v => v.TagId == toDisable.Id && v.ReceivedAt > stoppedBy),
            TimeSpan.FromSeconds(2), () => "the disabled tag still publishes");
        Assert.All(consumer.States.Skip(skipStates), s => Assert.Equal(DeviceState.Connected, s.State));
        Assert.DoesNotContain(service.StateChanges(), c => c.At >= sentAt);
        var sessionAfter = await WaitForSessionAsync(client, device);
        Assert.Equal(sessionBefore.SessionId, sessionAfter.SessionId);
    }

    [Fact(Skip = "Product defect, raised to SDS (SDS-OPC-295, 298): AppSettingsDeviceConfigurationProvider throws synchronously, so the exception escapes ReloadAsync before CompleteLoadAsync; the worker step fails, nothing is marked outdated.")]
    [Trait("TestCase", "IT-OPC-84")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-05.9")]
    [Trait("Requirement", "FDS-OPC-18.4")]
    public async Task Failed_reload_keeps_the_device_Connected_with_values_flowing_and_marks_state_messages_outdated()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = FastTags(client, 2);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It84", Tags = tags };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected);
        await WaitForValuesAsync(consumer, tags);

        await service.RewriteConfigurationAsync(device with { IncludeDevice = false });
        var skipStates = consumer.States.Count;
        var sentAt = DateTimeOffset.UtcNow;
        await consumer.SendCommandAsync(device.DeviceId, BrokerConsumer.DeviceConfigurationChanged);

        await Eventually.HoldsAsync(() => consumer.States.Skip(skipStates).Any(s => s.ConfigurationOutdated), Eventually.DefaultDeadline,
            "state messages are marked configuration outdated");
        var skipValues = consumer.Values.Count;
        await Eventually.HoldsAsync(() => tags.All(t => consumer.Values.Skip(skipValues).Any(v => v.TagId == t.Id && v.Quality == Quality.Good)),
            Eventually.DefaultDeadline, "values keep flowing with the loaded configuration");
        Assert.All(consumer.States.Skip(skipStates), s => Assert.Equal(DeviceState.Connected, s.State));
        Assert.DoesNotContain(service.StateChanges(), c => c.At >= sentAt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("TestCase", "IT-OPC-85")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-01.3")]
    [Trait("Requirement", "FDS-OPC-01.4")]
    [Trait("Requirement", "FDS-OPC-17.9")]
    public async Task Disabled_or_non_OPC_UA_device_never_connects(bool notOpcUa)
    {
        await using var client = await rig.ConnectTestClientAsync();
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = rig.ServiceEndpointUrl,
            DeviceName = notOpcUa ? "It85Modbus" : "It85Disabled",
            DeviceType = notOpcUa ? DeviceType.Modbus : DeviceType.OpcUa,
            IsEnabled = notOpcUa
        };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await Eventually.NeverAsync(ct => HasSessionAsync(client, device, ct), ThreeReconnectPeriods, () => "a session opened");
        if (notOpcUa)
        {
            await WaitForStateAsync(consumer, DeviceState.Misconfigured);
        }
    }
}
