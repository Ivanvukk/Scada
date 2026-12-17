using System.Text.Json.Nodes;
using Scada.ManagementService.IntegrationTests.Rig;

namespace Scada.ManagementService.IntegrationTests.SystemTests;

/// <summary>
/// Device configurations survive a restart of the ManagementService.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "System")]
public sealed class RestartTests(PostgresFixture postgres)
{
    [Fact]
    [Trait("Requirement", "FDS-CFG-06.1")]
    [Trait("Requirement", "FDS-CFG-06.3")]
    [Trait("Requirement", "SDS-CFG-01")]
    [Trait("Requirement", "SDS-CFG-06")]
    [Trait("Requirement", "SDS-CFG-07")]
    [Trait("Requirement", "SDS-CFG-09")]
    [Trait("Requirement", "SDS-CFG-11")]
    [Trait("Requirement", "SDS-CFG-12")]
    public async Task Confirmed_creates_updates_and_deletes_are_returned_unchanged_after_a_restart()
    {
        var created = DeviceApi.NewDevice();
        var updated = DeviceApi.NewDevice();
        updated["description"] = "Ünïcode ✓ and \"quotes\"";
        updated["settings"] = """{ "endpointUrl": "opc.tcp://plc.example:4840", "nested": { "a": [1, 2.5, null] } }""";
        Guid createdId, updatedId, deletedId;
        await using (var before = postgres.StartService())
        {
            var client = before.CreateClient();
            createdId = await DeviceApi.CreateAsync(client, created);
            updatedId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
            using var put = await DeviceApi.PutAsync(client, updatedId, updated);
            Assert.True(put.IsSuccessStatusCode, $"Status {put.StatusCode}");
            deletedId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
            using var delete = await client.DeleteAsync($"{DeviceApi.Devices}/{deletedId}");
            Assert.True(delete.IsSuccessStatusCode, $"Status {delete.StatusCode}");
        }

        await using var after = postgres.StartService();
        var restarted = after.CreateClient();

        Assert.True(JsonNode.DeepEquals(created, DeviceApi.Items((await DeviceApi.GetAsync(restarted, createdId))!)));
        Assert.True(JsonNode.DeepEquals(updated, DeviceApi.Items((await DeviceApi.GetAsync(restarted, updatedId))!)));
        Assert.Null(await DeviceApi.GetAsync(restarted, deletedId));
    }
}
