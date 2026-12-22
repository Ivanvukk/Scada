using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Scada.ManagementService.IntegrationTests.Rig;

namespace Scada.ManagementService.IntegrationTests.SystemTests;

/// <summary>
/// Configuration errors of device create and update requests through the HTTP interface.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "System")]
public sealed class ConfigurationErrorTests(PostgresFixture postgres)
{
    [Theory]
    [Trait("Requirement", "FDS-CFG-05.4")]
    [Trait("Requirement", "SDS-CFG-22")]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    public async Task Create_with_a_body_that_is_not_a_json_object_is_rejected_with_400_and_stores_nothing(string text)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var before = (await DeviceApi.ListAsync(client)).Count;

        using var response = await client.PostAsync(DeviceApi.Devices, DeviceApi.Json(text));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(before, (await DeviceApi.ListAsync(client)).Count);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.4")]
    [Trait("Requirement", "SDS-CFG-22")]
    public async Task Update_with_a_body_that_is_not_a_json_object_is_rejected_with_400_and_changes_nothing()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var body = DeviceApi.NewDevice();
        var id = await DeviceApi.CreateAsync(client, body);

        using var response = await client.PutAsync($"{DeviceApi.Devices}/{id}", DeviceApi.Json("[1, 2]"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(JsonNode.DeepEquals(body, DeviceApi.Items((await DeviceApi.GetAsync(client, id))!)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.1")]
    [Trait("Requirement", "FDS-CFG-05.2")]
    [Trait("Requirement", "FDS-CFG-05.3")]
    [Trait("Requirement", "FDS-CFG-05.21")]
    [Trait("Requirement", "FDS-CFG-05.8")]
    [Trait("Requirement", "FDS-CFG-05.17")]
    [Trait("Requirement", "FDS-CFG-05.11")]
    [Trait("Requirement", "SDS-CFG-23")]
    [Trait("Requirement", "SDS-CFG-24")]
    [Trait("Requirement", "SDS-CFG-25")]
    public async Task Create_with_errors_reports_every_error_by_item_with_422_and_stores_nothing()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var before = (await DeviceApi.ListAsync(client)).Count;
        var body = new JsonObject { ["deviceType"] = 7, ["isEnabled"] = "yes", ["description"] = "missing name and settings" };

        using var response = await DeviceApi.PostAsync(client, body);

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal(["deviceType", "isEnabled", "name", "settings"], errors.Select(e => e.Key).Order(StringComparer.Ordinal));
        Assert.Equal(before, (await DeviceApi.ListAsync(client)).Count);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.2")]
    [Trait("Requirement", "FDS-CFG-05.17")]
    [Trait("Requirement", "SDS-CFG-25")]
    public async Task Update_with_errors_is_rejected_with_422_and_leaves_the_stored_configuration_unchanged()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var body = DeviceApi.NewDevice();
        var id = await DeviceApi.CreateAsync(client, body);

        using var response = await DeviceApi.PutAsync(client, id, new JsonObject { ["name"] = "changed", ["deviceType"] = 1 });

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal(["settings"], errors.Select(e => e.Key));
        Assert.True(JsonNode.DeepEquals(body, DeviceApi.Items((await DeviceApi.GetAsync(client, id))!)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.6")]
    [Trait("Requirement", "FDS-CFG-05.3")]
    [Trait("Requirement", "SDS-CFG-26")]
    public async Task Create_with_the_name_of_another_device_is_a_configuration_error_on_name()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var name = DeviceApi.UniqueName();
        await DeviceApi.CreateAsync(client, DeviceApi.NewDevice(name));

        using var response = await DeviceApi.PostAsync(client, DeviceApi.NewDevice(name));

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal(["name"], errors.Select(e => e.Key));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.12")]
    [Trait("Requirement", "SDS-CFG-26")]
    [Trait("Requirement", "SDS-CFG-27")]
    public async Task Names_that_differ_only_in_case_are_different_names()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var name = DeviceApi.UniqueName();
        await DeviceApi.CreateAsync(client, DeviceApi.NewDevice(name));

        using var response = await DeviceApi.PostAsync(client, DeviceApi.NewDevice(name.ToLowerInvariant()));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.6")]
    [Trait("Requirement", "SDS-CFG-26")]
    public async Task Update_to_the_name_of_another_device_is_an_error_but_keeping_its_own_name_is_not()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var other = DeviceApi.NewDevice();
        await DeviceApi.CreateAsync(client, other);
        var own = DeviceApi.NewDevice();
        var id = await DeviceApi.CreateAsync(client, own);

        using var clash = await DeviceApi.PutAsync(client, id, DeviceApi.NewDevice(other["name"]!.GetValue<string>()));
        own["description"] = "Same name, new description";
        using var keep = await DeviceApi.PutAsync(client, id, own);

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(clash);
        Assert.Equal(["name"], errors.Select(e => e.Key));
        Assert.True(keep.IsSuccessStatusCode, $"Status {keep.StatusCode}");
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.6")]
    [Trait("Requirement", "SDS-CFG-27")]
    public async Task Concurrent_creates_with_one_name_store_one_device_and_report_the_rest_as_name_errors()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var name = DeviceApi.UniqueName();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => DeviceApi.PostAsync(client, DeviceApi.NewDevice(name))));

        try
        {
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
            foreach (var rejected in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
            {
                var errors = await DeviceApi.AssertConfigurationErrorsAsync(rejected);
                Assert.Equal(["name"], errors.Select(e => e.Key));
            }

            var list = await DeviceApi.ListAsync(client);
            Assert.Single(list, d => d!["name"]!.GetValue<string>() == name);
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
    [Trait("Requirement", "SDS-CFG-20")]
    public async Task Enabled_request_without_a_boolean_is_rejected_and_changes_nothing()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var body = DeviceApi.NewDevice();
        var id = await DeviceApi.CreateAsync(client, body);

        using var missing = await client.PutAsync($"{DeviceApi.Devices}/{id}/enabled", DeviceApi.Json("{}"));
        using var text = await client.PutAsync($"{DeviceApi.Devices}/{id}/enabled", DeviceApi.Json("""{ "isEnabled": "false" }"""));

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, text.StatusCode);
        Assert.True(JsonNode.DeepEquals(body, DeviceApi.Items((await DeviceApi.GetAsync(client, id))!)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.14")]
    [Trait("Requirement", "SDS-CFG-72")]
    public async Task Create_with_an_empty_name_is_a_configuration_error_on_name()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();

        using var response = await DeviceApi.PostAsync(client, DeviceApi.NewDevice(""));

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal(["name"], errors.Select(e => e.Key));
        Assert.Equal(["The name must not be empty."], errors["name"]!.AsArray().Select(m => m!.GetValue<string>()));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.17")]
    [Trait("Requirement", "SDS-CFG-74")]
    public async Task Create_with_a_required_item_set_to_null_reports_that_a_value_is_required()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var body = DeviceApi.NewDevice();
        body["settings"] = null;

        using var response = await DeviceApi.PostAsync(client, body);

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal(["settings"], errors.Select(e => e.Key));
        Assert.Equal(["A value is required."], errors["settings"]!.AsArray().Select(m => m!.GetValue<string>()));
    }
}
