using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Scada.ManagementService.IntegrationTests.Rig;

namespace Scada.ManagementService.IntegrationTests.SystemTests;

/// <summary>
/// Tag create, read, list, update, delete, and enabled flag through the HTTP interface, on a PostgreSQL container.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "System")]
public sealed class TagOperationTests(PostgresFixture postgres)
{
    [Fact]
    [Trait("Requirement", "FDS-CFG-02.1")]
    [Trait("Requirement", "FDS-CFG-02.10")]
    [Trait("Requirement", "SDS-CFG-35")]
    public async Task Create_for_a_device_stores_the_tag_and_returns_201_with_its_new_id()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = TagApi.NewTag();
        body["id"] = Guid.NewGuid().ToString();

        using var response = await TagApi.PostForDeviceAsync(client, deviceId, body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        var id = Guid.Parse(created["id"]!.GetValue<string>());
        Assert.NotEqual(body["id"]!.GetValue<string>(), id.ToString());
        Assert.Equal(7, id.Version);
        Assert.Equal($"/api/tags/{id}", response.Headers.Location?.OriginalString);
        Assert.Equal(deviceId, TagApi.DeviceId(created));
        body.Remove("id");
        var stored = (await TagApi.GetAsync(client, id))!;
        Assert.Equal(deviceId, TagApi.DeviceId(stored));
        Assert.True(JsonNode.DeepEquals(body, TagApi.Items(stored)));
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-02.6")]
    [Trait("Requirement", "SDS-CFG-36")]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task Create_for_a_missing_or_deleted_device_reports_404_and_stores_nothing(bool archived, bool validBody)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = Guid.NewGuid();
        if (archived)
        {
            deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
            using var delete = await client.DeleteAsync($"{DeviceApi.Devices}/{deviceId}");
        }

        var body = TagApi.NewTag();
        var name = body["name"]!.GetValue<string>();
        if (!validBody)
        {
            body.Remove("address");
        }

        using var response = await TagApi.PostForDeviceAsync(client, deviceId, body);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(await TagApi.ListAsync(client), t => t!["name"]!.GetValue<string>() == name);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.2")]
    [Trait("Requirement", "SDS-CFG-37")]
    public async Task Read_returns_every_stored_item_with_camel_case_names_and_integer_enums()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = TagApi.NewTag();
        var id = await TagApi.CreateForDeviceAsync(client, deviceId, body);

        using var response = await client.GetAsync($"{TagApi.Tags}/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var names = document.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal);
        Assert.Equal(
            ["address", "dataAccess", "dataType", "deadband", "decimalPlaces", "description", "deviceId", "engineeringUnit", "id",
             "isEnabled", "name", "rawMax", "rawMin", "scaledMax", "scaledMin", "scanRate", "tagType"],
            names);
        Assert.Equal(JsonValueKind.Number, document.RootElement.GetProperty("tagType").ValueKind);
        Assert.True(JsonNode.DeepEquals(body, TagApi.Items(JsonNode.Parse(document.RootElement.GetRawText())!.AsObject())));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.3")]
    [Trait("Requirement", "SDS-CFG-38")]
    public async Task List_by_device_returns_every_tag_of_that_device_only()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var otherDeviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var first = await TagApi.CreateForDeviceAsync(client, deviceId, TagApi.NewTag());
        var second = await TagApi.CreateForDeviceAsync(client, deviceId, TagApi.NewTag());
        await TagApi.CreateForDeviceAsync(client, otherDeviceId, TagApi.NewTag());
        await TagApi.CreateAsync(client, TagApi.NewTag());

        var list = await TagApi.ListAsync(client, deviceId);

        Assert.Equal([first, second], TagApi.Ids(list).Order());
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-02.14")]
    [Trait("Requirement", "SDS-CFG-38")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task List_by_a_missing_or_deleted_device_reports_404(bool archived)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = Guid.NewGuid();
        if (archived)
        {
            deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
            await TagApi.CreateForDeviceAsync(client, deviceId, TagApi.NewTag());
            using var delete = await client.DeleteAsync($"{DeviceApi.Devices}/{deviceId}");
        }

        using var response = await client.GetAsync(TagApi.DeviceTags(deviceId));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.9")]
    [Trait("Requirement", "FDS-CFG-02.11")]
    [Trait("Requirement", "SDS-CFG-39")]
    public async Task List_includes_the_unchanged_tags_of_a_deleted_device()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = TagApi.NewTag();
        var id = await TagApi.CreateForDeviceAsync(client, deviceId, body);
        using var delete = await client.DeleteAsync($"{DeviceApi.Devices}/{deviceId}");

        var list = await TagApi.ListAsync(client);

        var tag = list.Select(t => t!.AsObject()).Single(t => t["id"]!.GetValue<string>() == id.ToString());
        Assert.Equal(deviceId, TagApi.DeviceId(tag));
        Assert.True(JsonNode.DeepEquals(body, TagApi.Items(tag)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.4")]
    [Trait("Requirement", "FDS-CFG-02.10")]
    [Trait("Requirement", "FDS-CFG-02.12")]
    [Trait("Requirement", "SDS-CFG-40")]
    [Trait("Requirement", "SDS-CFG-69")]
    public async Task Update_replaces_the_whole_configuration_and_keeps_the_id()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var id = await TagApi.CreateForDeviceAsync(client, deviceId, TagApi.NewTag());
        var update = new JsonObject
        {
            ["id"] = Guid.NewGuid().ToString(),
            ["deviceId"] = deviceId.ToString(),
            ["name"] = TagApi.UniqueName(),
            ["description"] = "Changed",
            ["tagType"] = 1,
            ["dataAccess"] = 2,
            ["dataType"] = 3,
            ["address"] = "40001",
            ["engineeringUnit"] = "bar",
            ["rawMin"] = null,
            ["rawMax"] = null,
            ["scaledMin"] = 1.5,
            ["scaledMax"] = 2.5,
            ["decimalPlaces"] = 3,
            ["scanRate"] = 5000,
            ["deadband"] = 1.25,
            ["isEnabled"] = false,
        };

        using var response = await TagApi.PutAsync(client, id, update);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var returned = await response.Content.ReadFromJsonAsync<JsonObject>();
        var stored = (await TagApi.GetAsync(client, id))!;
        Assert.True(JsonNode.DeepEquals(stored, returned));
        Assert.Equal(id.ToString(), stored["id"]!.GetValue<string>());
        Assert.Equal(deviceId, TagApi.DeviceId(stored));
        Assert.True(JsonNode.DeepEquals(TagApi.Items(update), TagApi.Items(stored)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.13")]
    [Trait("Requirement", "SDS-CFG-40")]
    public async Task Update_that_leaves_out_items_stores_their_default_values()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var id = await TagApi.CreateAsync(client, TagApi.NewTag());
        var name = TagApi.UniqueName();
        var update = new JsonObject { ["deviceId"] = null, ["name"] = name, ["tagType"] = 2, ["dataType"] = 0, ["address"] = "M0.0" };

        using var response = await TagApi.PutAsync(client, id, update);

        Assert.True(response.IsSuccessStatusCode, $"Status {response.StatusCode}");
        var expected = JsonNode.Parse(
            $$"""
            { "name": "{{name}}", "description": "", "tagType": 2, "dataAccess": 2, "dataType": 0, "address": "M0.0",
              "engineeringUnit": "", "rawMin": null, "rawMax": null, "scaledMin": null, "scaledMax": null,
              "decimalPlaces": 2, "scanRate": 1000, "deadband": 0, "isEnabled": true }
            """);
        Assert.True(JsonNode.DeepEquals(expected, TagApi.Items((await TagApi.GetAsync(client, id))!)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.18")]
    [Trait("Requirement", "SDS-CFG-75")]
    [Trait("Requirement", "SDS-CFG-76")]
    public async Task Create_with_null_optional_items_stores_their_default_values()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var device = DeviceApi.NewDevice();
        device["reconnectPeriod"] = null;
        var tag = TagApi.NewTag();
        tag["decimalPlaces"] = null;
        tag["scanRate"] = null;
        tag["deadband"] = null;

        var deviceId = await DeviceApi.CreateAsync(client, device);
        var tagId = await TagApi.CreateAsync(client, tag);

        Assert.Equal(5000, (await DeviceApi.GetAsync(client, deviceId))!["reconnectPeriod"]!.GetValue<int>());
        var stored = (await TagApi.GetAsync(client, tagId))!;
        Assert.Equal(2, stored["decimalPlaces"]!.GetValue<int>());
        Assert.Equal(1000, stored["scanRate"]!.GetValue<int>());
        Assert.Equal(0.0, stored["deadband"]!.GetValue<double>());
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.15")]
    [Trait("Requirement", "SDS-CFG-40")]
    [Trait("Requirement", "SDS-CFG-62")]
    public async Task Update_moves_the_tag_to_another_device()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var fromDevice = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var toDevice = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = TagApi.NewTag();
        var id = await TagApi.CreateForDeviceAsync(client, fromDevice, body);
        body["deviceId"] = toDevice.ToString();

        using var response = await TagApi.PutAsync(client, id, body);

        Assert.True(response.IsSuccessStatusCode, $"Status {response.StatusCode}");
        Assert.Equal(toDevice, TagApi.DeviceId((await TagApi.GetAsync(client, id))!));
        Assert.Empty(await TagApi.ListAsync(client, fromDevice));
        Assert.Equal([id], TagApi.Ids(await TagApi.ListAsync(client, toDevice)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.5")]
    [Trait("Requirement", "SDS-CFG-41")]
    public async Task Delete_removes_the_tag_from_storage()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var id = await TagApi.CreateAsync(client, TagApi.NewTag());

        using var response = await client.DeleteAsync($"{TagApi.Tags}/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(await TagApi.GetAsync(client, id));
        Assert.DoesNotContain(id, TagApi.Ids(await TagApi.ListAsync(client)));
        await using var restarted = postgres.StartService();
        Assert.Null(await TagApi.GetAsync(restarted.CreateClient(), id));
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-02.7")]
    [Trait("Requirement", "SDS-CFG-42")]
    [InlineData("GET", "")]
    [InlineData("PUT", "")]
    [InlineData("DELETE", "")]
    [InlineData("PUT", "/enabled")]
    public async Task Request_for_a_tag_that_does_not_exist_reports_404_problem(string method, string suffix)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), $"{TagApi.Tags}/{Guid.NewGuid()}{suffix}");
        if (method == "PUT")
        {
            var body = TagApi.NewTag();
            body["deviceId"] = null;
            request.Content = DeviceApi.Json(suffix == "" ? body.ToJsonString() : """{ "isEnabled": false }""");
        }

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal(404, problem["status"]!.GetValue<int>());
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-04.1")]
    [Trait("Requirement", "FDS-CFG-04.2")]
    [Trait("Requirement", "SDS-CFG-43")]
    [Trait("Requirement", "SDS-CFG-44")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Enabled_flag_is_stored_and_returned_in_later_reads_with_other_items_unchanged(bool enabled)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = TagApi.NewTag();
        body["isEnabled"] = !enabled;
        var id = await TagApi.CreateForDeviceAsync(client, deviceId, body);

        using var response = await client.PutAsync($"{TagApi.Tags}/{id}/enabled", DeviceApi.Json($$"""{ "isEnabled": {{(enabled ? "true" : "false")}} }"""));

        Assert.True(response.IsSuccessStatusCode, $"Status {response.StatusCode}");
        body["isEnabled"] = enabled;
        var stored = (await TagApi.GetAsync(client, id))!;
        Assert.Equal(deviceId, TagApi.DeviceId(stored));
        Assert.True(JsonNode.DeepEquals(body, TagApi.Items(stored)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.17")]
    [Trait("Requirement", "SDS-CFG-60")]
    [Trait("Requirement", "SDS-CFG-61")]
    public async Task Create_without_a_device_stores_the_tag_with_no_device_and_ignores_a_device_id_in_the_body()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = TagApi.NewTag();
        body["deviceId"] = deviceId.ToString();

        using var response = await TagApi.PostAsync(client, body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        var id = Guid.Parse(created["id"]!.GetValue<string>());
        Assert.Equal(7, id.Version);
        Assert.Equal($"/api/tags/{id}", response.Headers.Location?.OriginalString);
        var stored = (await TagApi.GetAsync(client, id))!;
        Assert.Null(TagApi.DeviceId(stored));
        Assert.True(JsonNode.DeepEquals(TagApi.Items(body), TagApi.Items(stored)));
        Assert.Empty(await TagApi.ListAsync(client, deviceId));
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-02.17")]
    [Trait("Requirement", "SDS-CFG-61")]
    [InlineData("not-a-guid")]
    [InlineData(42)]
    public async Task Create_without_a_device_ignores_a_device_id_item_of_any_type(object deviceId)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var body = TagApi.NewTag();
        body["deviceId"] = JsonValue.Create(deviceId);

        var id = await TagApi.CreateAsync(client, body);

        Assert.Null(TagApi.DeviceId((await TagApi.GetAsync(client, id))!));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.20")]
    [Trait("Requirement", "SDS-CFG-39")]
    [Trait("Requirement", "SDS-CFG-63")]
    public async Task List_includes_the_tags_without_a_device()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var body = TagApi.NewTag();
        var id = await TagApi.CreateAsync(client, body);

        var list = await TagApi.ListAsync(client);

        var tag = list.Select(t => t!.AsObject()).Single(t => t["id"]!.GetValue<string>() == id.ToString());
        Assert.Null(TagApi.DeviceId(tag));
        Assert.True(JsonNode.DeepEquals(body, TagApi.Items(tag)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.18")]
    [Trait("Requirement", "SDS-CFG-40")]
    [Trait("Requirement", "SDS-CFG-62")]
    public async Task Update_sets_the_device_of_a_tag_without_a_device()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = TagApi.NewTag();
        var id = await TagApi.CreateAsync(client, body);
        body["deviceId"] = deviceId.ToString();

        using var response = await TagApi.PutAsync(client, id, body);

        Assert.True(response.IsSuccessStatusCode, $"Status {response.StatusCode}");
        Assert.Equal(deviceId, TagApi.DeviceId((await TagApi.GetAsync(client, id))!));
        Assert.Equal([id], TagApi.Ids(await TagApi.ListAsync(client, deviceId)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.19")]
    [Trait("Requirement", "SDS-CFG-40")]
    [Trait("Requirement", "SDS-CFG-62")]
    public async Task Update_with_an_explicit_null_device_id_removes_the_device_of_the_tag()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = TagApi.NewTag();
        var id = await TagApi.CreateForDeviceAsync(client, deviceId, body);
        body["deviceId"] = null;

        using var response = await TagApi.PutAsync(client, id, body);

        Assert.True(response.IsSuccessStatusCode, $"Status {response.StatusCode}");
        var stored = (await TagApi.GetAsync(client, id))!;
        Assert.Null(TagApi.DeviceId(stored));
        Assert.True(JsonNode.DeepEquals(TagApi.Items(body), TagApi.Items(stored)));
        Assert.Empty(await TagApi.ListAsync(client, deviceId));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.22")]
    [Trait("Requirement", "FDS-CFG-05.2")]
    [Trait("Requirement", "SDS-CFG-40")]
    [Trait("Requirement", "SDS-CFG-65")]
    public async Task Update_without_a_device_id_item_reports_a_configuration_error_and_changes_nothing()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = TagApi.NewTag();
        var id = await TagApi.CreateForDeviceAsync(client, deviceId, body);
        var update = TagApi.NewTag();

        using var response = await TagApi.PutAsync(client, id, update);

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.True(errors.ContainsKey("deviceId"));
        var stored = (await TagApi.GetAsync(client, id))!;
        Assert.Equal(deviceId, TagApi.DeviceId(stored));
        Assert.True(JsonNode.DeepEquals(body, TagApi.Items(stored)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.16")]
    [Trait("Requirement", "SDS-CFG-40")]
    [Trait("Requirement", "SDS-CFG-62")]
    public async Task Update_to_a_deleted_device_reports_a_configuration_error_and_changes_nothing()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deletedDevice = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        using var delete = await client.DeleteAsync($"{DeviceApi.Devices}/{deletedDevice}");
        var id = await TagApi.CreateAsync(client, TagApi.NewTag());
        var update = TagApi.NewTag();
        update["deviceId"] = deletedDevice.ToString();

        using var response = await TagApi.PutAsync(client, id, update);

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.True(errors.ContainsKey("deviceId"));
        Assert.Null(TagApi.DeviceId((await TagApi.GetAsync(client, id))!));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.2")]
    [Trait("Requirement", "SDS-CFG-35")]
    public async Task Create_with_a_configuration_error_reports_422_and_stores_nothing()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = TagApi.NewTag();
        body["tagType"] = 99;

        using var response = await TagApi.PostForDeviceAsync(client, deviceId, body);

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.True(errors.ContainsKey("tagType"));
        Assert.Empty(await TagApi.ListAsync(client, deviceId));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.7")]
    [Trait("Requirement", "SDS-CFG-46")]
    [Trait("Requirement", "SDS-CFG-47")]
    public async Task Concurrent_creates_with_one_name_store_one_tag_and_report_the_name_error_for_the_others()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var name = TagApi.UniqueName();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => TagApi.PostAsync(client, TagApi.NewTag(name))));

        try
        {
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
            foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
            {
                var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
                Assert.True(errors.ContainsKey("name"));
            }

            Assert.Single(await TagApi.ListAsync(client), t => t!["name"]!.GetValue<string>() == name);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.15")]
    [Trait("Requirement", "SDS-CFG-73")]
    public async Task Create_with_an_empty_name_is_a_configuration_error_on_name()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();

        using var response = await TagApi.PostAsync(client, TagApi.NewTag(""));

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal(["name"], errors.Select(e => e.Key));
        Assert.Equal(["The name must not be empty."], errors["name"]!.AsArray().Select(m => m!.GetValue<string>()));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.19")]
    [Trait("Requirement", "SDS-CFG-77")]
    public async Task Create_with_an_empty_part_between_dots_is_a_configuration_error_on_name()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();

        using var response = await TagApi.PostAsync(client, TagApi.NewTag("A..B"));

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal(["name"], errors.Select(e => e.Key));
        Assert.Equal(["The name must not have an empty part between dots."], errors["name"]!.AsArray().Select(m => m!.GetValue<string>()));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.19")]
    [Trait("Requirement", "SDS-CFG-77")]
    public async Task Update_with_an_empty_part_between_dots_is_a_configuration_error_on_name()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var id = await TagApi.CreateForDeviceAsync(client, deviceId, TagApi.NewTag());
        var update = TagApi.NewTag("A..B");
        update["deviceId"] = deviceId.ToString();

        using var response = await TagApi.PutAsync(client, id, update);

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal(["name"], errors.Select(e => e.Key));
        Assert.Equal(["The name must not have an empty part between dots."], errors["name"]!.AsArray().Select(m => m!.GetValue<string>()));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.17")]
    [Trait("Requirement", "SDS-CFG-74")]
    public async Task Create_with_a_required_item_set_to_null_reports_that_a_value_is_required()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var body = TagApi.NewTag();
        body["address"] = null;

        using var response = await TagApi.PostAsync(client, body);

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal(["address"], errors.Select(e => e.Key));
        Assert.Equal(["A value is required."], errors["address"]!.AsArray().Select(m => m!.GetValue<string>()));
    }
}
