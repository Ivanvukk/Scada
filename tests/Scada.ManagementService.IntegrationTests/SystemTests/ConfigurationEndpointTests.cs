using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.ManagementService.IntegrationTests.Rig;
using Scada.ManagementService.Persistence;

namespace Scada.ManagementService.IntegrationTests.SystemTests;

/// <summary>
/// The configuration endpoint through the HTTP interface, on a PostgreSQL container.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "System")]
public sealed class ConfigurationEndpointTests(PostgresFixture postgres)
{
    /// <summary>Same options as <c>ManagementServiceConfigurationProvider</c> reads the body with.</summary>
    private static readonly JsonSerializerOptions ProviderOptions = new(JsonSerializerDefaults.Web);

    private static string ConfigurationPath(Guid deviceId) => $"{DeviceApi.Devices}/{deviceId}/configuration";

    [Fact]
    [Trait("Requirement", "FDS-CFG-07.1")]
    [Trait("Requirement", "FDS-CFG-07.2")]
    [Trait("Requirement", "FDS-CFG-07.4")]
    [Trait("Requirement", "SDS-CFG-50")]
    [Trait("Requirement", "SDS-CFG-51")]
    [Trait("Requirement", "SDS-CFG-53")]
    public async Task Document_holds_the_device_and_all_its_tags_with_camel_case_names_and_integer_enums()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceBody = DeviceApi.NewDevice();
        var deviceId = await DeviceApi.CreateAsync(client, deviceBody);
        var tagBody = TagApi.NewTag();
        var first = await TagApi.CreateForDeviceAsync(client, deviceId, tagBody);
        var second = await TagApi.CreateForDeviceAsync(client, deviceId, TagApi.NewTag());

        using var response = await client.GetAsync(ConfigurationPath(deviceId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var document = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal(["device", "tags"], document.Select(p => p.Key).Order(StringComparer.Ordinal));
        var device = document["device"]!.AsObject();
        Assert.Equal(deviceId, Guid.Parse(device["id"]!.GetValue<string>()));
        Assert.True(JsonNode.DeepEquals(deviceBody, DeviceApi.Items(device)));
        Assert.Equal(JsonValueKind.Number, device["deviceType"]!.GetValueKind());
        var tags = document["tags"]!.AsArray();
        Assert.Equal([first, second], TagApi.Ids(tags).Order());
        var firstTag = tags.Single(t => Guid.Parse(t!["id"]!.GetValue<string>()) == first)!.AsObject();
        Assert.Equal(deviceId, TagApi.DeviceId(firstTag));
        Assert.True(JsonNode.DeepEquals(tagBody, TagApi.Items(firstTag)));
        Assert.Equal(JsonValueKind.Number, firstTag["tagType"]!.GetValueKind());
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-07.3")]
    [Trait("Requirement", "SDS-CFG-52")]
    public async Task Document_holds_a_disabled_device_and_its_disabled_tags_with_their_enabled_flags()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceBody = DeviceApi.NewDevice();
        deviceBody["isEnabled"] = false;
        var deviceId = await DeviceApi.CreateAsync(client, deviceBody);
        var disabledTag = TagApi.NewTag();
        disabledTag["isEnabled"] = false;
        var disabled = await TagApi.CreateForDeviceAsync(client, deviceId, disabledTag);
        var enabled = await TagApi.CreateForDeviceAsync(client, deviceId, TagApi.NewTag());

        var document = await GetDocumentAsync(client, deviceId);

        Assert.False(document["device"]!["isEnabled"]!.GetValue<bool>());
        var flags = document["tags"]!.AsArray()
            .ToDictionary(t => Guid.Parse(t!["id"]!.GetValue<string>()), t => t!["isEnabled"]!.GetValue<bool>());
        Assert.Equal(2, flags.Count);
        Assert.False(flags[disabled]);
        Assert.True(flags[enabled]);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-07.2")]
    [Trait("Requirement", "FDS-CFG-02.21")]
    [Trait("Requirement", "SDS-CFG-51")]
    [Trait("Requirement", "SDS-CFG-64")]
    public async Task Document_leaves_out_tags_without_a_device_and_tags_of_other_devices()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var otherDeviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var own = await TagApi.CreateForDeviceAsync(client, deviceId, TagApi.NewTag());
        await TagApi.CreateForDeviceAsync(client, otherDeviceId, TagApi.NewTag());
        await TagApi.CreateAsync(client, TagApi.NewTag());

        var document = await GetDocumentAsync(client, deviceId);

        Assert.Equal([own], TagApi.Ids(document["tags"]!.AsArray()));
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-07.5")]
    [Trait("Requirement", "SDS-CFG-54")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Missing_or_deleted_device_reports_404_with_problem_details(bool archived)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = Guid.NewGuid();
        if (archived)
        {
            deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
            await TagApi.CreateForDeviceAsync(client, deviceId, TagApi.NewTag());
            using var delete = await client.DeleteAsync($"{DeviceApi.Devices}/{deviceId}");
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        }

        using var response = await client.GetAsync(ConfigurationPath(deviceId));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal(404, problem["status"]!.GetValue<int>());
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-07.6")]
    [Trait("Requirement", "SDS-CFG-55")]
    public async Task Next_call_returns_the_changed_configuration()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceBody = DeviceApi.NewDevice();
        var deviceId = await DeviceApi.CreateAsync(client, deviceBody);
        var tagBody = TagApi.NewTag();
        var tagId = await TagApi.CreateForDeviceAsync(client, deviceId, tagBody);
        await GetDocumentAsync(client, deviceId);

        deviceBody["reconnectPeriod"] = 7500;
        using (var update = await DeviceApi.PutAsync(client, deviceId, deviceBody))
        {
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        }

        tagBody["deviceId"] = deviceId.ToString();
        tagBody["scanRate"] = 2000;
        using (var update = await TagApi.PutAsync(client, tagId, tagBody))
        {
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        }

        var added = await TagApi.CreateForDeviceAsync(client, deviceId, TagApi.NewTag());

        var document = await GetDocumentAsync(client, deviceId);

        Assert.Equal(7500, document["device"]!["reconnectPeriod"]!.GetValue<int>());
        var tags = document["tags"]!.AsArray();
        Assert.Equal([tagId, added], TagApi.Ids(tags).Order());
        Assert.Equal(2000, tags.Single(t => Guid.Parse(t!["id"]!.GetValue<string>()) == tagId)!["scanRate"]!.GetValue<int>());
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-07.4")]
    [Trait("Requirement", "SDS-CFG-53")]
    public async Task Document_parses_into_Device_and_Tag_with_web_defaults_as_the_device_service_does()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceBody = DeviceApi.NewDevice();
        var deviceId = await DeviceApi.CreateAsync(client, deviceBody);
        var tagBody = TagApi.NewTag();
        var tagId = await TagApi.CreateForDeviceAsync(client, deviceId, tagBody);

        var document = await client.GetFromJsonAsync<ProviderDocument>(ConfigurationPath(deviceId), ProviderOptions);

        var device = document!.Device!;
        Assert.Equal(deviceId, device.Id);
        Assert.Equal(deviceBody["name"]!.GetValue<string>(), device.Name);
        Assert.Equal(deviceBody["description"]!.GetValue<string>(), device.Description);
        Assert.Equal(DeviceType.OpcUa, device.DeviceType);
        Assert.True(device.IsEnabled);
        Assert.Equal(2500, device.ReconnectPeriod);
        Assert.Equal((DeviceAuthentication)1, device.Authentication);
        Assert.Equal(Guid.Parse(deviceBody["credentialId"]!.GetValue<string>()), device.CredentialId);
        Assert.Equal(deviceBody["settings"]!.GetValue<string>(), device.Settings);
        var tag = Assert.Single(document.Tags!);
        Assert.Equal(tagId, tag.Id);
        Assert.Equal(deviceId, tag.DeviceId);
        Assert.Equal(tagBody["name"]!.GetValue<string>(), tag.Name);
        Assert.Equal(tagBody["description"]!.GetValue<string>(), tag.Description);
        Assert.Equal((TagType)0, tag.TagType);
        Assert.Equal((DataAccess)0, tag.DataAccess);
        Assert.Equal((DataType)6, tag.DataType);
        Assert.Equal("ns=2;s=Barrel.Zone1", tag.Address);
        Assert.Equal("degC", tag.EngineeringUnit);
        Assert.Equal(0.5, tag.RawMin);
        Assert.Equal(27648.5, tag.RawMax);
        Assert.Equal(-10.25, tag.ScaledMin);
        Assert.Equal(400.75, tag.ScaledMax);
        Assert.Equal(1, tag.DecimalPlaces);
        Assert.Equal(250, tag.ScanRate);
        Assert.Equal(0.5, tag.Deadband);
        Assert.True(tag.IsEnabled);
    }

    [Fact]
    [Trait("Category", "Performance")]
    [Trait("Requirement", "FDS-CFG-08.1")]
    [Trait("Requirement", "FDS-CFG-08.2")]
    [Trait("Requirement", "SDS-CFG-56")]
    [Trait("Requirement", "SDS-CFG-57")]
    public async Task Fifty_devices_with_10000_tags_on_one_device_are_stored_and_its_document_is_returned()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var devices = Enumerable.Range(0, 50)
            .Select(_ => new Device { Name = DeviceApi.UniqueName(), DeviceType = DeviceType.OpcUa })
            .ToList();
        var deviceIds = devices.Select(d => d.Id).ToList();
        var tags = Enumerable.Range(0, 10_000)
            .Select(i => new Tag { Name = TagApi.UniqueName(), DeviceId = devices[0].Id, Address = $"ns=2;i={i}" })
            .ToList();
        await using (var scope = service.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();
            db.Devices.AddRange(devices);
            db.Tags.AddRange(tags);
            await db.SaveChangesAsync();
        }

        try
        {
            Assert.Equal(50, (await DeviceApi.ListAsync(client)).Count(d => deviceIds.Contains(Guid.Parse(d!["id"]!.GetValue<string>()))));

            var document = await GetDocumentAsync(client, devices[0].Id);

            Assert.Equal(10_000, document["tags"]!.AsArray().Count);
        }
        finally
        {
            // The container is shared by the collection, so the bulk rows are removed for the tests that list everything.
            await using var scope = service.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();
            await db.Tags.Where(t => t.DeviceId == devices[0].Id).ExecuteDeleteAsync();
            await db.Devices.Where(d => deviceIds.Contains(d.Id)).ExecuteDeleteAsync();
        }
    }

    private static async Task<JsonObject> GetDocumentAsync(HttpClient client, Guid deviceId)
    {
        using var response = await client.GetAsync(ConfigurationPath(deviceId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    /// <summary>Same shape as <c>ManagementServiceConfigurationProvider.ConfigurationDocument</c>.</summary>
    private sealed record ProviderDocument(Device? Device, List<Tag>? Tags);
}
