using Opc.Ua;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Scada.OpcUaDeviceService.OpcUa;
using Xunit.Abstractions;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section A of the OPC UA integration test plan: connection and session, observed on OPC PLC and the broker.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class ConnectionAndSessionTests(RigFixture rig, ITestOutputHelper output)
{
    [Theory]
    [InlineData(OpcUaSecurityMode.None)]
    [InlineData(OpcUaSecurityMode.Sign)]
    [InlineData(OpcUaSecurityMode.SignAndEncrypt)]
    [Trait("TestCase", "IT-OPC-01")]
    [Trait("Requirement", "FDS-OPC-06.1")]
    [Trait("Requirement", "FDS-OPC-17.2")]
    [Trait("Requirement", "FDS-OPC-17.3")]
    public async Task Service_connects_with_the_configured_security_mode_and_reports_Connecting_then_Connected(OpcUaSecurityMode securityMode)
    {
        await using var client = await rig.ConnectTestClientAsync();
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = rig.ServiceEndpointUrl,
            DeviceName = $"It01{securityMode}",
            SecurityMode = securityMode
        };
        var sessionsBefore = await client.CurrentSessionCountAsync();
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await Eventually.HoldsAsync(async () => await client.CurrentSessionCountAsync() == sessionsBefore + 1, Eventually.DefaultDeadline,
            $"CurrentSessionCount rises from {sessionsBefore} by 1");
        await Eventually.HoldsAsync(() => consumer.StateChanges().Contains(DeviceState.Connected), Eventually.DefaultDeadline,
            "a device state message reports Connected");
        // The order is read from the state change log: a change made before the service's own broker connection
        // is open is not published (reported to the SDS owner), so the Connecting message can be missing at start.
        Assert.Equal([DeviceState.Connecting, DeviceState.Connected],
            StateChangesLogged(service).SkipWhile(state => state != DeviceState.Connecting).Take(2));

        var session = await client.SessionNamedAsync($"Scada.{device.DeviceName}");
        Assert.NotNull(session);
        var security = Assert.Single(await client.SessionSecurityDiagnosticsAsync(), s => s.SessionId == session.SessionId);
        Assert.Equal(Enum.Parse<MessageSecurityMode>(securityMode.ToString()), security.SecurityMode);
    }

    private static IEnumerable<DeviceState> StateChangesLogged(ServiceUnderTest service)
    {
        foreach (var entry in service.Logs.Entries)
        {
            if (entry.Properties.TryGetValue("New", out var state) && state is DeviceState deviceState)
            {
                yield return deviceState;
            }
        }
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-02")]
    [Trait("Requirement", "FDS-OPC-06.2")]
    [Trait("Requirement", "FDS-OPC-06.3")]
    public async Task Session_is_named_after_the_device_and_has_the_configured_session_timeout()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Line1", SessionTimeout = 10000 };

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        SessionDiagnosticsDataType? session = null;
        await Eventually.HoldsAsync(async () => (session = await client.SessionNamedAsync("Scada.Line1")) is not null, Eventually.DefaultDeadline,
            "OPC PLC lists a session named Scada.Line1");
        // OPC PLC shows the revised timeout; it accepts 10000 ms because its maximum is 3600000 ms.
        Assert.Equal(10000, session!.ActualSessionTimeout);
    }
}
