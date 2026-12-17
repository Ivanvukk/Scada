using System.Security.Cryptography;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.ContainerTests;

/// <summary>
/// Container cases of the OPC UA integration test plan: the service runs from its container image on the rig network.
/// </summary>
[Collection(ContainerCollection.Name)]
[Trait("Category", "Container")]
public sealed class ContainerTests(ServiceImageFixture images, ITestOutputHelper output)
{
    // Container start, .NET start, and the first connect, on a loaded laptop.
    private static readonly TimeSpan StartDeadline = TimeSpan.FromSeconds(60);

    // Grace period of docker stop, equal to the host's default shutdown timeout of 30 s. A kill after it gives exit code 137.
    private static readonly TimeSpan StopGrace = TimeSpan.FromSeconds(30);

    private RigFixture Rig => images.Rig;

    [ContainerFact]
    [Trait("TestCase", "IT-SVC-40")]
    [Trait("Requirement", "FDS-OPC-22.2")]
    [Trait("Requirement", "SDS-OPC-155")]
    [Trait("Requirement", "SDS-OPC-245")]
    public async Task Service_runs_as_a_container_image_and_publishes_a_tag()
    {
        output.WriteLine(images.Summary());
        await using var client = await Rig.ConnectTestClientAsync();
        var tag = FastTags(client, 1)[0];
        var device = Device("ItSvc40") with { Tags = [tag] };
        await using var consumer = await BrokerConsumer.StartAsync(Rig.DirectBrokerUri, device.DeviceId, [tag.Id]);

        await using var service = await ServiceContainer.StartAsync(images, device, output);

        await WaitForStateAsync(consumer, DeviceState.Connected, StartDeadline);
        await Eventually.HoldsAsync(() => consumer.Values.Any(v => v.TagId == tag.Id && v.Quality == Quality.Good), Eventually.DefaultDeadline,
            "the tag publishes a Good value");
    }

    [ContainerFact]
    [Trait("TestCase", "IT-SVC-41")]
    [Trait("Requirement", "FDS-OPC-07.5")]
    [Trait("Requirement", "SDS-OPC-49")]
    [Trait("Requirement", "SDS-OPC-50")]
    [Trait("Requirement", "SDS-OPC-342")]
    public async Task Service_presents_the_same_certificate_after_the_container_is_recreated()
    {
        output.WriteLine(images.Summary());
        await using var client = await Rig.ConnectTestClientAsync();
        var device = Device("ItSvc41");
        const string hostName = "opcua-device-it41";
        var volume = new VolumeBuilder().WithName($"scada-it-pki-{Guid.NewGuid():N}").Build();
        await volume.CreateAsync();
        try
        {
            string first;
            await using (var service = await ServiceContainer.StartAsync(images, device, output, volume, hostName))
            {
                first = await ClientCertificateThumbprintAsync(client, device);
            }

            // The first container is removed, and its session is gone, before the new container starts.
            await Eventually.HoldsAsync(async ct => !await HasSessionAsync(client, device, ct), StopGrace,
                $"no session named Scada.{device.DeviceName} is left");

            await using var recreated = await ServiceContainer.StartAsync(images, device, output, volume, hostName);
            var second = await ClientCertificateThumbprintAsync(client, device);

            output.WriteLine($"Thumbprint before: {first}, after: {second}");
            Assert.Equal(first, second);
        }
        finally
        {
            await volume.DeleteAsync();
        }
    }

    [ContainerFact]
    [Trait("TestCase", "IT-SVC-42")]
    [Trait("Requirement", "FDS-OPC-19.4")]
    [Trait("Requirement", "FDS-OPC-19.5")]
    [Trait("Requirement", "SDS-OPC-136")]
    [Trait("Requirement", "SDS-OPC-137")]
    [Trait("Requirement", "SDS-OPC-310")]
    public async Task Container_exits_with_code_0_when_the_session_close_fails_on_docker_stop()
    {
        output.WriteLine(images.Summary());
        var device = Device("ItSvc42");
        await using var consumer = await BrokerConsumer.StartAsync(Rig.DirectBrokerUri, device.DeviceId, []);
        await using var service = await ServiceContainer.StartAsync(images, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected, StartDeadline);

        await Rig.Proxies.AddToxicAsync(Rig.OpcPlc.ProxyName, "silence", "timeout", "upstream", new Dictionary<string, int> { ["timeout"] = 0 });
        try
        {
            await service.StopAsync(StopGrace);

            Assert.Equal(0, await service.Container.GetExitCodeAsync());
            var entries = await service.LogEntriesAsync();
            Assert.Contains(entries, e => e.TryGetProperty("LogLevel", out var level) && level.GetString() == "Error"
                && e.TryGetProperty("Message", out var message) && message.GetString()?.Contains("Closing the session", StringComparison.Ordinal) == true);
        }
        finally
        {
            await Rig.Proxies.RemoveToxicAsync(Rig.OpcPlc.ProxyName, "silence");
        }
    }

    [ContainerFact]
    [Trait("TestCase", "IT-SVC-43")]
    [Trait("Requirement", "FDS-OPC-20.6")]
    [Trait("Requirement", "SDS-OPC-339")]
    public async Task Health_probe_in_the_image_exits_0_while_the_service_is_healthy_also_when_the_device_is_not_Connected()
    {
        output.WriteLine(images.Summary());
        var device = Device("ItSvc43");
        await using var consumer = await BrokerConsumer.StartAsync(Rig.DirectBrokerUri, device.DeviceId, []);
        await using var service = await ServiceContainer.StartAsync(images, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected, StartDeadline);

        Assert.Equal(0, await RunHealthProbeAsync(service, "Connected"));

        // OPC PLC unreachable: the device leaves Connected, the liveness check the probe calls stays healthy.
        var skip = consumer.States.Count;
        await Rig.Proxies.SetEnabledAsync(Rig.OpcPlc.ProxyName, false);
        try
        {
            await WaitForStateAsync(consumer, DeviceState.Connecting, skip: skip);

            Assert.Equal(0, await RunHealthProbeAsync(service, "not Connected"));
            Assert.NotEqual(DeviceState.Connected, consumer.States[^1].State);
        }
        finally
        {
            await Rig.Proxies.SetEnabledAsync(Rig.OpcPlc.ProxyName, true);
        }
    }

    /// <summary>Runs the command of the healthcheck in deploy/opcua-device-service/compose.yaml in the container, and returns its exit code.</summary>
    private async Task<long?> RunHealthProbeAsync(ServiceContainer service, string deviceState)
    {
        var probe = await service.Container.ExecAsync(["dotnet", "/app/Scada.HealthProbe.dll"]);
        output.WriteLine($"Probe with the device {deviceState}: exit code {probe.ExitCode}, stdout: {probe.Stdout}, stderr: {probe.Stderr}");
        return probe.ExitCode;
    }

    /// <summary>The standard device on the shared OPC PLC through the proxy, with auto-accept on: trust is not under test here.</summary>
    private TestDeviceConfiguration Device(string name) => new()
    {
        EndpointUrl = Rig.OpcPlc.NetworkEndpointUrl,
        DeviceName = name,
        AutoAcceptUntrustedCertificates = true
    };

    /// <summary>Waits for the device's session on OPC PLC and returns the SHA-1 thumbprint of the client certificate it presented.</summary>
    private static async Task<string> ClientCertificateThumbprintAsync(OpcUaTestClient client, TestDeviceConfiguration device)
    {
        Opc.Ua.SessionDiagnosticsDataType? session = null;
        await Eventually.HoldsAsync(async ct => (session = await client.SessionNamedAsync($"Scada.{device.DeviceName}", ct)) is not null,
            StartDeadline, $"OPC PLC lists a session named Scada.{device.DeviceName}");
        var security = Assert.Single(await client.SessionSecurityDiagnosticsAsync(), s => s.SessionId == session!.SessionId);
        var certificate = security.ClientCertificate.ToArray();
        Assert.NotEmpty(certificate);
        return Convert.ToHexString(SHA1.HashData(certificate));
    }
}
