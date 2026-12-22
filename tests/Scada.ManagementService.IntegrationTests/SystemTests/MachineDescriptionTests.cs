using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;
using Scada.ManagementService.IntegrationTests.Rig;
using Scada.ManagementService.Persistence;
using Scada.Messaging;

namespace Scada.ManagementService.IntegrationTests.SystemTests;

/// <summary>
/// Machine descriptions end to end: discovery result messages on the broker, and the configuration interface.
/// </summary>
[Collection(MessagingCollection.Name)]
[Trait("Category", "Integration")]
public sealed class MachineDescriptionTests(MessagingFixture rig)
{
    private static readonly DateTime ReportTime = new(2026, 12, 22, 9, 30, 0, 125, DateTimeKind.Utc);

    // Port 1 on the loopback address refuses the connection at once.
    private static readonly Uri UnreachableBroker = new("amqp://127.0.0.1:1/");

    // AMQP reply code for a queue that is exclusive to another connection.
    private const ushort ResourceLocked = 405;

    /// <summary>
    /// Waits until the service has declared its discovery queue, so a published message is routed to it.
    /// The queue is exclusive to the service's connection, so a passive declare of the test answers 405 RESOURCE_LOCKED.
    /// </summary>
    private static async Task WaitForConsumerAsync(IConnection connection) =>
        await Eventually.HoldsAsync(async ct =>
        {
            await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
            try
            {
                await channel.QueueDeclarePassiveAsync(BrokerContracts.ManagementDiscoveryQueue, ct);
                return false;
            }
            catch (OperationInterruptedException ex)
            {
                return ex.ShutdownReason?.ReplyCode == ResourceLocked;
            }
        }, Eventually.DefaultDeadline, "the ManagementService declares scada.management.device-discovery");

    private static async Task PublishResultAsync(IConnection connection, Guid deviceId, byte[] body)
    {
        await using var channel = await connection.CreateChannelAsync();
        var properties = new BasicProperties { ContentType = "application/json", DeliveryMode = DeliveryModes.Transient };
        await channel.BasicPublishAsync(BrokerContracts.DeviceDiscoveryExchange, $"device.{deviceId}", mandatory: false, properties, body.AsMemory());
    }

    /// <summary>Publishes a discovery result for a new device and waits until the configuration interface returns it.</summary>
    private async Task<(Guid DeviceId, byte[] Body)> StoreForNewDeviceAsync(HttpClient client, IConnection connection)
    {
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = MachineDescriptionApi.NewResult(deviceId, ReportTime);
        await WaitForConsumerAsync(connection);
        await PublishResultAsync(connection, deviceId, body);
        await Eventually.HoldsAsync(
            async _ => await MachineDescriptionApi.GetAsync(client, deviceId) is not null, Eventually.DefaultDeadline, "the Machine description is stored");
        return (deviceId, body);
    }

    [Fact]
    [Trait("Requirement", "FDS-MD-01.1")]
    [Trait("Requirement", "FDS-MD-01.3")]
    [Trait("Requirement", "FDS-MD-01.4")]
    [Trait("Requirement", "SDS-MD-01")]
    [Trait("Requirement", "SDS-MD-02")]
    [Trait("Requirement", "SDS-MD-03")]
    [Trait("Requirement", "SDS-MD-36")]
    [Trait("Requirement", "SDS-MD-06")]
    [Trait("Requirement", "SDS-MD-13")]
    [Trait("Requirement", "SDS-MD-14")]
    [Trait("Requirement", "SDS-MD-21")]
    [Trait("Requirement", "SDS-MD-22")]
    [Trait("Requirement", "SDS-MD-29")]
    [Trait("Requirement", "SDS-MD-30")]
    public async Task A_published_discovery_result_is_returned_with_its_report_time()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();

        var (deviceId, body) = await StoreForNewDeviceAsync(client, connection);

        var description = await MachineDescriptionApi.GetAsync(client, deviceId);
        Assert.NotNull(description);
        Assert.Equal("2026-12-22T09:30:00.125Z", description["reportTime"]!.GetValue<string>());
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(body), description["content"]));
    }

    [Fact]
    [Trait("Requirement", "FDS-MD-01.10")]
    [Trait("Requirement", "SDS-MD-23")]
    [Trait("Requirement", "SDS-MD-24")]
    [Trait("Requirement", "SDS-MD-31")]
    public async Task Get_reports_a_missing_machine_description_and_a_missing_device_with_404()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());

        using var none = await client.GetAsync(MachineDescriptionApi.MachineDescription(deviceId));
        using var unknown = await client.GetAsync(MachineDescriptionApi.MachineDescription(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, none.StatusCode);
        Assert.Equal("application/problem+json", none.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Machine description not found", (await none.Content.ReadFromJsonAsync<JsonObject>())!["title"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("Device not found", (await unknown.Content.ReadFromJsonAsync<JsonObject>())!["title"]!.GetValue<string>());
    }

    [Fact]
    [Trait("Requirement", "FDS-MD-01.6")]
    [Trait("Requirement", "SDS-MD-29")]
    public async Task An_unreadable_message_is_dropped_and_the_next_message_is_stored()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        await WaitForConsumerAsync(connection);

        await PublishResultAsync(connection, deviceId, Encoding.UTF8.GetBytes("{ broken"));
        await PublishResultAsync(connection, deviceId, MachineDescriptionApi.NewResult(deviceId, ReportTime));

        await Eventually.HoldsAsync(
            async _ => await MachineDescriptionApi.GetAsync(client, deviceId) is not null, Eventually.DefaultDeadline, "the valid message is stored");
    }

    [Fact]
    [Trait("Requirement", "FDS-MD-01.8")]
    [Trait("Requirement", "SDS-MD-19")]
    [Trait("Requirement", "SDS-MD-20")]
    public async Task Deleting_a_device_deletes_its_machine_description()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var (deviceId, _) = await StoreForNewDeviceAsync(client, connection);

        using var delete = await client.DeleteAsync($"{DeviceApi.Devices}/{deviceId}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        await using var scope = service.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();
        Assert.False(await db.MachineDescriptions.AnyAsync(m => m.DeviceId == deviceId));
    }

    [Fact]
    [Trait("Requirement", "FDS-MD-01.7")]
    [Trait("Requirement", "SDS-MD-16")]
    [Trait("Requirement", "SDS-MD-18")]
    public async Task A_machine_description_is_returned_unchanged_after_a_restart()
    {
        Guid deviceId;
        JsonObject? before;
        await using (var first = rig.StartService())
        {
            var client = first.CreateClient();
            await using var connection = await rig.ConnectAsync();
            (deviceId, _) = await StoreForNewDeviceAsync(client, connection);
            before = await MachineDescriptionApi.GetAsync(client, deviceId);
        }

        await using var restarted = rig.StartService();
        var after = await MachineDescriptionApi.GetAsync(restarted.CreateClient(), deviceId);

        Assert.NotNull(after);
        Assert.True(JsonNode.DeepEquals(before, after));
    }

    [Fact]
    [Trait("Requirement", "FDS-MD-01.9")]
    [Trait("Requirement", "SDS-MD-20")]
    public async Task Disabling_a_device_keeps_its_machine_description()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var (deviceId, _) = await StoreForNewDeviceAsync(client, connection);
        var before = await MachineDescriptionApi.GetAsync(client, deviceId);

        using var disable = await client.PutAsync($"{DeviceApi.Devices}/{deviceId}/enabled", DeviceApi.Json("""{"isEnabled":false}"""));

        Assert.Equal(HttpStatusCode.NoContent, disable.StatusCode);
        Assert.True(JsonNode.DeepEquals(before, await MachineDescriptionApi.GetAsync(client, deviceId)));
    }

    [Fact]
    [Trait("Requirement", "FDS-MD-03.1")]
    [Trait("Requirement", "SDS-MD-03")]
    [Trait("Requirement", "SDS-MD-34")]
    public async Task Without_a_broker_the_configuration_interface_works()
    {
        await using var service = new ManagementServiceFactory(rig.ConnectionString, brokerUri: UnreachableBroker);
        var client = service.CreateClient();

        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());

        Assert.NotNull(await DeviceApi.GetAsync(client, deviceId));
    }
}
