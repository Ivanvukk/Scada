using System.Text;
using Microsoft.Extensions.Logging;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Sections K and L of the general integration test plan: startup, configuration, and credentials.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class ServiceLevelTests(RigFixture rig, ITestOutputHelper output)
{
    [Fact]
    [Trait("TestCase", "IT-SVC-01")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-17.1")]
    public async Task Service_starts_Stopped_and_publishes_every_tag_of_its_local_configuration()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = FastTags(client, 3);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc01", Tags = tags };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await WaitForValuesAsync(consumer, tags);
        Assert.Equal(DeviceState.Stopped, service.StateChanges()[0].Previous);
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-02")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-22.1")]
    public async Task Each_instance_publishes_only_its_own_device_state_and_tags()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tagsA = FastTags(client, 2, "A");
        // Other fast nodes than A, so a value proves which instance monitors it.
        var fastB = FastTags(client, 4, "B");
        TestTag[] tagsB = [fastB[2], fastB[3]];
        var deviceA = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc02A", Tags = tagsA };
        var deviceB = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc02B", Tags = tagsB };
        await using var consumerA = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, deviceA.DeviceId, tagsA.Select(t => t.Id));
        await using var consumerB = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, deviceB.DeviceId, tagsB.Select(t => t.Id));
        await using var serviceB = await ServiceUnderTest.StartAsync(rig, deviceB, output);
        var serviceA = await ServiceUnderTest.StartAsync(rig, deviceA, output);
        try
        {
            await WaitForValuesAsync(consumerA, tagsA);
            await WaitForValuesAsync(consumerB, tagsB);
        }
        finally
        {
            await serviceA.DisposeAsync();
        }

        // Instance A is gone: everything for device A stops, everything for device B goes on, so each came from its own instance.
        var stoppedAt = DateTimeOffset.UtcNow;
        var skipB = consumerB.Values.Count;
        var skipStatesB = consumerB.States.Count;
        await Eventually.NeverAsync(
            () => consumerA.States.Any(s => s.ReceivedAt > stoppedAt) || consumerA.Values.Any(v => v.ReceivedAt > stoppedAt),
            TimeSpan.FromSeconds(2), () => "device A messages after its instance stopped");
        Assert.True(consumerB.States.Count > skipStatesB, "Device B heartbeats go on");
        Assert.All(tagsB, t => Assert.Contains(consumerB.Values.Skip(skipB), v => v.TagId == t.Id));
        Assert.All(consumerA.States, s => Assert.Equal(deviceA.DeviceId, s.DeviceId));
        Assert.All(consumerB.States, s => Assert.Equal(deviceB.DeviceId, s.DeviceId));
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-03")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-22.9")]
    public async Task Device_with_1000_active_tags_connects_and_publishes_every_first_value_within_10_s()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = Enumerable.Range(0, RigFixture.LoadNodeCount)
            .Select(i => new TestTag(RigFixture.LoadNode(i), client.TestAddress(RigFixture.LoadNode(i)), DataType.Int32))
            .ToArray();
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc03", Tags = tags };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.New == DeviceState.Connected), TimeSpan.FromSeconds(30),
            "Connected with 1,000 tags");
        var connectedAt = service.StateChanges().First(c => c.New == DeviceState.Connected).At;
        var remaining = connectedAt + TimeSpan.FromSeconds(10) - DateTimeOffset.UtcNow;
        await Eventually.HoldsAsync(() => consumer.Values.Select(v => v.TagId).Distinct().Count() == tags.Length,
            remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero,
            () => $"the first value of every tag within 10 s of Connected; got {consumer.Values.Select(v => v.TagId).Distinct().Count()}");
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-04")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-04.2")]
    public async Task Credential_in_the_device_settings_is_not_used()
    {
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = rig.ServiceEndpointUrl,
            DeviceName = "Svc04",
            Authentication = DeviceAuthentication.UserName,
            CredentialId = Guid.NewGuid(),
            ExtraSettings = new Dictionary<string, string> { ["UserName"] = rig.OpcPlcUser, ["Password"] = rig.OpcPlcUserPassword }
        };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await WaitForStateAsync(consumer, DeviceState.Misconfigured);
        Assert.Contains(service.Logs.Entries, e => e.Level == LogLevel.Error
            && e.Exception?.Message.Contains("Svc04", StringComparison.Ordinal) == true
            && e.Exception.Message.Contains("missing Credential", StringComparison.Ordinal));
        Assert.DoesNotContain(service.StateChanges(), c => c.New == DeviceState.Connected);
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-05")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-04.4")]
    public async Task Credential_is_not_written_to_disk()
    {
        var credentialId = Guid.NewGuid();
        var secrets = new TestSecretStore();
        secrets.SetItem(credentialId, "UserName", rig.OpcPlcUser);
        secrets.SetItem(credentialId, "Password", rig.OpcPlcUserPassword);
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = rig.ServiceEndpointUrl,
            DeviceName = "Svc05",
            Authentication = DeviceAuthentication.UserName,
            CredentialId = credentialId
        };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output, secrets: secrets);
        await WaitForStateAsync(consumer, DeviceState.Connected);

        await service.StopAsync(service.ShutdownTimeout);

        // The PKI folder lies inside the content root, so one search covers both.
        byte[][] patterns =
        [
            Encoding.UTF8.GetBytes(rig.OpcPlcUserPassword),
            Encoding.Unicode.GetBytes(rig.OpcPlcUserPassword),
            Encoding.BigEndianUnicode.GetBytes(rig.OpcPlcUserPassword)
        ];
        var files = Directory.GetFiles(service.ContentRoot, "*", SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var bytes = await File.ReadAllBytesAsync(file);
            Assert.All(patterns, pattern => Assert.True(bytes.AsSpan().IndexOf(pattern) < 0, $"{file} holds the password"));
        }
    }
}
