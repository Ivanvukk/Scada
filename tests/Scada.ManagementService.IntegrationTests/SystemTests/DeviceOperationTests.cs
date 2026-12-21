using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Scada.ManagementService.IntegrationTests.Rig;

namespace Scada.ManagementService.IntegrationTests.SystemTests;

/// <summary>
/// Device create, read, list, update, delete, and enabled flag through the HTTP interface, on a PostgreSQL container.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "System")]
public sealed class DeviceOperationTests(PostgresFixture postgres)
{
    [Fact]
    [Trait("Requirement", "FDS-CFG-01.1")]
    [Trait("Requirement", "FDS-CFG-01.7")]
    [Trait("Requirement", "SDS-CFG-12")]
    [Trait("Requirement", "SDS-CFG-14")]
    public async Task Create_stores_the_device_and_returns_201_with_its_new_id()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var body = DeviceApi.NewDevice();
        body["id"] = Guid.NewGuid().ToString();

        using var response = await DeviceApi.PostAsync(client, body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        var id = Guid.Parse(created["id"]!.GetValue<string>());
        Assert.NotEqual(body["id"]!.GetValue<string>(), id.ToString());
        Assert.Equal(7, id.Version);
        Assert.Equal($"/api/devices/{id}", response.Headers.Location?.OriginalString);
        body.Remove("id");
        Assert.True(JsonNode.DeepEquals(body, DeviceApi.Items((await DeviceApi.GetAsync(client, id))!)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-01.2")]
    [Trait("Requirement", "FDS-CFG-07.4")]
    [Trait("Requirement", "SDS-CFG-03")]
    [Trait("Requirement", "SDS-CFG-04")]
    [Trait("Requirement", "SDS-CFG-05")]
    [Trait("Requirement", "SDS-CFG-15")]
    public async Task Read_returns_every_stored_item_with_camel_case_names_and_integer_enums()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var body = DeviceApi.NewDevice();
        var id = await DeviceApi.CreateAsync(client, body);

        using var response = await client.GetAsync($"{DeviceApi.Devices}/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var names = document.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal);
        Assert.Equal(
            ["authentication", "credentialId", "description", "deviceType", "id", "isEnabled", "name", "reconnectPeriod", "settings"],
            names);
        Assert.Equal(JsonValueKind.Number, document.RootElement.GetProperty("deviceType").ValueKind);
        Assert.Equal(JsonValueKind.Number, document.RootElement.GetProperty("authentication").ValueKind);
        Assert.Equal(JsonValueKind.String, document.RootElement.GetProperty("settings").ValueKind);
        Assert.True(JsonNode.DeepEquals(body, DeviceApi.Items(JsonNode.Parse(document.RootElement.GetRawText())!.AsObject())));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-01.3")]
    [Trait("Requirement", "SDS-CFG-16")]
    public async Task List_returns_every_stored_device()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var first = DeviceApi.NewDevice();
        var second = DeviceApi.NewDevice();
        var firstId = await DeviceApi.CreateAsync(client, first);
        var secondId = await DeviceApi.CreateAsync(client, second);

        var list = await DeviceApi.ListAsync(client);

        var byId = list.Select(d => d!.AsObject()).ToDictionary(d => Guid.Parse(d["id"]!.GetValue<string>()));
        Assert.True(JsonNode.DeepEquals(first, DeviceApi.Items(byId[firstId])));
        Assert.True(JsonNode.DeepEquals(second, DeviceApi.Items(byId[secondId])));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-01.4")]
    [Trait("Requirement", "FDS-CFG-01.7")]
    [Trait("Requirement", "FDS-CFG-01.8")]
    [Trait("Requirement", "SDS-CFG-12")]
    [Trait("Requirement", "SDS-CFG-17")]
    [Trait("Requirement", "SDS-CFG-68")]
    public async Task Update_replaces_the_whole_configuration_and_keeps_the_id()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var id = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var update = new JsonObject
        {
            ["id"] = Guid.NewGuid().ToString(),
            ["name"] = DeviceApi.UniqueName(),
            ["description"] = "Changed",
            ["deviceType"] = 2,
            ["isEnabled"] = false,
            ["reconnectPeriod"] = 10000,
            ["authentication"] = 0,
            ["credentialId"] = null,
            ["settings"] = "{}",
        };

        using var response = await DeviceApi.PutAsync(client, id, update);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var returned = await response.Content.ReadFromJsonAsync<JsonObject>();
        var stored = (await DeviceApi.GetAsync(client, id))!;
        Assert.True(JsonNode.DeepEquals(stored, returned));
        Assert.Equal(id.ToString(), stored["id"]!.GetValue<string>());
        update.Remove("id");
        Assert.True(JsonNode.DeepEquals(update, DeviceApi.Items(stored)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-01.9")]
    [Trait("Requirement", "SDS-CFG-17")]
    [Trait("Requirement", "SDS-CFG-28")]
    public async Task Update_that_leaves_out_items_stores_their_default_values()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var id = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var name = DeviceApi.UniqueName();

        using var response = await DeviceApi.PutAsync(client, id, new JsonObject { ["name"] = name, ["deviceType"] = 1, ["settings"] = "{}" });

        Assert.True(response.IsSuccessStatusCode, $"Status {response.StatusCode}");
        var expected = new JsonObject
        {
            ["name"] = name,
            ["description"] = "",
            ["deviceType"] = 1,
            ["isEnabled"] = true,
            ["reconnectPeriod"] = 5000,
            ["authentication"] = 0,
            ["credentialId"] = null,
            ["settings"] = "{}",
        };
        Assert.True(JsonNode.DeepEquals(expected, DeviceApi.Items((await DeviceApi.GetAsync(client, id))!)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-01.5")]
    [Trait("Requirement", "FDS-CFG-01.6")]
    [Trait("Requirement", "SDS-CFG-13")]
    [Trait("Requirement", "SDS-CFG-18")]
    [Trait("Requirement", "SDS-CFG-19")]
    public async Task Deleted_device_is_no_longer_returned_in_reads_or_lists()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var id = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());

        using var response = await client.DeleteAsync($"{DeviceApi.Devices}/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(await DeviceApi.GetAsync(client, id));
        Assert.DoesNotContain(await DeviceApi.ListAsync(client), d => d!["id"]!.GetValue<string>() == id.ToString());
        using var secondDelete = await client.DeleteAsync($"{DeviceApi.Devices}/{id}");
        Assert.Equal(HttpStatusCode.NotFound, secondDelete.StatusCode);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-01.5")]
    [Trait("Requirement", "FDS-CFG-05.13")]
    [Trait("Requirement", "SDS-CFG-13")]
    [Trait("Requirement", "SDS-CFG-26")]
    [Trait("Requirement", "SDS-CFG-27")]
    public async Task Name_of_a_deleted_device_can_be_used_by_a_new_device()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var name = DeviceApi.UniqueName();
        var id = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice(name));
        using var delete = await client.DeleteAsync($"{DeviceApi.Devices}/{id}");

        using var response = await DeviceApi.PostAsync(client, DeviceApi.NewDevice(name));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-01.6")]
    [Trait("Requirement", "SDS-CFG-19")]
    [InlineData("GET", "")]
    [InlineData("PUT", "")]
    [InlineData("DELETE", "")]
    [InlineData("PUT", "/enabled")]
    public async Task Request_for_a_device_that_does_not_exist_reports_404_problem(string method, string suffix)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), $"{DeviceApi.Devices}/{Guid.NewGuid()}{suffix}");
        if (method == "PUT")
        {
            request.Content = DeviceApi.Json(suffix == "" ? DeviceApi.NewDevice().ToJsonString() : """{ "isEnabled": false }""");
        }

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal(404, problem["status"]!.GetValue<int>());
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-03.1")]
    [Trait("Requirement", "FDS-CFG-03.2")]
    [Trait("Requirement", "SDS-CFG-20")]
    [Trait("Requirement", "SDS-CFG-21")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Enabled_flag_is_stored_and_returned_in_later_reads_with_other_items_unchanged(bool enabled)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var body = DeviceApi.NewDevice();
        body["isEnabled"] = !enabled;
        var id = await DeviceApi.CreateAsync(client, body);

        using var response = await client.PutAsync($"{DeviceApi.Devices}/{id}/enabled", DeviceApi.Json($$"""{ "isEnabled": {{(enabled ? "true" : "false")}} }"""));

        Assert.True(response.IsSuccessStatusCode, $"Status {response.StatusCode}");
        body["isEnabled"] = enabled;
        Assert.True(JsonNode.DeepEquals(body, DeviceApi.Items((await DeviceApi.GetAsync(client, id))!)));
    }
}
