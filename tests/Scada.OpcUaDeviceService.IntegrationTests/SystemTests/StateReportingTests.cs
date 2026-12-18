using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section N of the general integration test plan: device state reporting.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class StateReportingTests(RigFixture rig, ITestOutputHelper output)
{
    /// <summary>Limit of FDS-OPC-18.2 and 18.3, with 500 ms for the broker and the test consumer.</summary>
    /// <remarks>Still rules out a missing state message and a state published only every 2 s.</remarks>
    private static readonly TimeSpan StateMessageLimit = TimeSpan.FromMilliseconds(1500);

    private const string BrokerAvailable = "Message broker is available";

    [Fact]
    [Trait("TestCase", "IT-SVC-15")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-18.1")]
    [Trait("Requirement", "FDS-OPC-18.2")]
    public async Task Every_state_change_is_logged_with_both_states_and_published_within_1_s()
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc15" };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected);

        var lostFrom = DateTimeOffset.UtcNow;
        await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, false);
        try
        {
            await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= lostFrom && c.New == DeviceState.Connecting),
                Eventually.DefaultDeadline, "Connecting after the loss");
        }
        finally
        {
            await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, true);
        }

        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= lostFrom && c.New == DeviceState.Connected),
            Eventually.DefaultDeadline, "Connected again");
        // Room for the last change's message.
        await Eventually.NeverAsync(() => false, StateMessageLimit, () => string.Empty);

        // FDS-OPC-18.1: each entry names the previous and the new state, and they chain.
        var changes = service.StateChanges();
        for (var i = 1; i < changes.Count; i++)
        {
            Assert.Equal(changes[i - 1].New, changes[i].Previous);
        }

        // FDS-OPC-18.2: the broker link is up the whole time, so each change after the first broker connection has its message within 1 s.
        var brokerUp = service.Logs.Entries.First(e => e.Message.Contains(BrokerAvailable, StringComparison.Ordinal)).Timestamp;
        var states = consumer.States;
        foreach (var change in changes.Where(c => c.At > brokerUp))
        {
            Assert.True(states.Any(s => s.State == change.New && s.ReceivedAt >= change.At && s.ReceivedAt <= change.At + StateMessageLimit),
                $"{change.Previous} -> {change.New} at {change.At:HH:mm:ss.fff} has a state message within 1 s");
        }
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-16")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-18.3")]
    public async Task State_message_is_published_at_least_every_1_s()
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc16" };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected);

        var from = consumer.States.Count - 1;
        await Eventually.NeverAsync(() => false, TimeSpan.FromSeconds(10), () => string.Empty);

        var times = consumer.States.Skip(from).Select(s => s.ReceivedAt).ToList();
        Assert.True(times.Count >= 10, $"At least 10 state messages in 10 s; got {times.Count}");
        for (var i = 1; i < times.Count; i++)
        {
            Assert.InRange(times[i] - times[i - 1], TimeSpan.Zero, StateMessageLimit);
        }
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-17")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-18.2")]
    [Trait("Requirement", "FDS-OPC-18.3")]
    public async Task State_changes_during_a_broker_outage_are_not_published_later()
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc17" };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected);

        var brokerDownAt = DateTimeOffset.UtcNow;
        await rig.Proxies.SetEnabledAsync(RigFixture.RabbitMqProxy, false);
        DateTimeOffset brokerUpAt;
        try
        {
            var lostFrom = DateTimeOffset.UtcNow;
            await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, false);
            try
            {
                await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= lostFrom && c.New == DeviceState.Connecting),
                    Eventually.DefaultDeadline, "Connecting during the broker outage");
            }
            finally
            {
                await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, true);
            }

            await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= lostFrom && c.New == DeviceState.Connected),
                Eventually.DefaultDeadline, "Connected in the log during the broker outage");
        }
        finally
        {
            await rig.Proxies.SetEnabledAsync(RigFixture.RabbitMqProxy, true);
            brokerUpAt = DateTimeOffset.UtcNow;
        }

        // The service is connected to the broker again once its client has recovered the connection.
        await Eventually.HoldsAsync(() => consumer.States.Any(s => s.ReceivedAt > brokerUpAt), TimeSpan.FromSeconds(15),
            "state messages after the broker is back");
        var recovered = service.Logs.Entries.Last(e => e.Message.Contains(BrokerAvailable, StringComparison.Ordinal)).Timestamp;
        var afterOutage = consumer.States.Where(s => s.ReceivedAt > brokerDownAt).ToList();
        Assert.All(afterOutage, s => Assert.Equal(DeviceState.Connected, s.State));
        Assert.InRange(afterOutage.First(s => s.ReceivedAt > brokerUpAt).ReceivedAt - recovered, TimeSpan.MinValue, StateMessageLimit);
    }
}
