using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.ManagementService.Contracts;
using Scada.ManagementService.Endpoints;
using Scada.ManagementService.IntegrationTests.Rig;
using Scada.ManagementService.Persistence;
using Scada.ManagementService.Requests;

namespace Scada.ManagementService.IntegrationTests.Requests;

/// <summary>
/// Database checks of <see cref="TagRequestValidator"/> on the migrated test database.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TagRequestValidatorTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ManagementServiceFactory _service = null!;
    private AsyncServiceScope _scope;

    private ManagementDbContext Db => _scope.ServiceProvider.GetRequiredService<ManagementDbContext>();

    /// <inheritdoc />
    public Task InitializeAsync()
    {
        _service = postgres.StartService();
        _scope = _service.Services.CreateAsyncScope();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _service.DisposeAsync();
    }

    private static string UniqueName() => "T_" + Guid.NewGuid().ToString("N");

    private static JsonObject Body(string name, Guid? deviceId = null, bool withDeviceId = false)
    {
        var body = new JsonObject { ["name"] = name, ["tagType"] = 0, ["dataType"] = 3, ["address"] = "40001" };
        if (withDeviceId)
        {
            body["deviceId"] = deviceId?.ToString();
        }

        return JsonNode.Parse(body.ToJsonString())!.AsObject();
    }

    private async Task<Tag> StoreTagAsync(string name, Guid? deviceId = null)
    {
        var tag = new Tag { Name = name, Address = "40001", DeviceId = deviceId };
        Db.Tags.Add(tag);
        await Db.SaveChangesAsync();
        return tag;
    }

    private async Task<Device> StoreDeviceAsync(bool archived = false)
    {
        var device = new Device { Name = UniqueName(), DeviceType = DeviceType.OpcUa };
        if (archived)
        {
            device.ArchivedAt = DateTime.UtcNow;
        }

        Db.Devices.Add(device);
        await Db.SaveChangesAsync();
        return device;
    }

    private Task<ConfigurationErrors> ValidateAsync(JsonObject body, Guid? tagId) =>
        new TagRequestValidator(Db, NullLogger<TagRequestValidator>.Instance).ValidateAsync(body, tagId, CancellationToken.None);

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.7")]
    [Trait("Requirement", "SDS-CFG-46")]
    public async Task Create_with_the_name_of_another_tag_is_an_error_on_name()
    {
        var name = UniqueName();
        await StoreTagAsync(name);

        var errors = (await ValidateAsync(Body(name), tagId: null)).ToDictionary();

        Assert.Equal(["name"], errors.Keys);
        Assert.Equal([TagRequestValidator.NameTaken], errors["name"]);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.7")]
    [Trait("Requirement", "SDS-CFG-46")]
    public async Task Name_of_a_tag_of_an_archived_device_still_counts()
    {
        var device = await StoreDeviceAsync(archived: true);
        var name = UniqueName();
        await StoreTagAsync(name, device.Id);

        var errors = (await ValidateAsync(Body(name), tagId: null)).ToDictionary();

        Assert.Equal(["name"], errors.Keys);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.12")]
    [Trait("Requirement", "SDS-CFG-46")]
    public async Task Names_that_differ_only_in_case_are_different_names()
    {
        var name = UniqueName();
        await StoreTagAsync(name);

        Assert.True((await ValidateAsync(Body(name.ToLowerInvariant()), tagId: null)).IsEmpty);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.7")]
    [Trait("Requirement", "SDS-CFG-46")]
    public async Task Update_keeping_its_own_name_is_not_an_error()
    {
        var tag = await StoreTagAsync(UniqueName());

        Assert.True((await ValidateAsync(Body(tag.Name, deviceId: null, withDeviceId: true), tag.Id)).IsEmpty);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.7")]
    [Trait("Requirement", "FDS-CFG-05.12")]
    [Trait("Requirement", "SDS-CFG-47")]
    public async Task Unique_index_violation_on_tag_name_gives_the_name_error()
    {
        var name = UniqueName();
        await StoreTagAsync(name);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => StoreTagAsync(name));
        var errors = ConfigurationResults.NameConflict(exception, TagConfiguration.NameIndex, TagItems.Name, TagRequestValidator.NameTaken)!.ToDictionary();

        Assert.Equal(["name"], errors.Keys);
        Assert.Equal([TagRequestValidator.NameTaken], errors["name"]);
    }

    [Fact]
    [Trait("Requirement", "SDS-CFG-47")]
    public async Task Other_save_failures_are_not_a_name_error()
    {
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => StoreTagAsync(UniqueName(), Guid.NewGuid()));

        Assert.Null(ConfigurationResults.NameConflict(exception, TagConfiguration.NameIndex, TagItems.Name, TagRequestValidator.NameTaken));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.15")]
    [Trait("Requirement", "FDS-CFG-02.18")]
    [Trait("Requirement", "SDS-CFG-49")]
    public async Task Update_to_an_existing_device_passes()
    {
        var device = await StoreDeviceAsync();
        var tag = await StoreTagAsync(UniqueName());

        Assert.True((await ValidateAsync(Body(tag.Name, device.Id, withDeviceId: true), tag.Id)).IsEmpty);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.16")]
    [Trait("Requirement", "SDS-CFG-49")]
    public async Task Update_to_a_missing_device_is_an_error_on_device_id()
    {
        var tag = await StoreTagAsync(UniqueName());

        var errors = (await ValidateAsync(Body(tag.Name, Guid.NewGuid(), withDeviceId: true), tag.Id)).ToDictionary();

        Assert.Equal(["deviceId"], errors.Keys);
        Assert.Equal([TagRequestValidator.DeviceNotFound], errors["deviceId"]);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.16")]
    [Trait("Requirement", "SDS-CFG-49")]
    public async Task Update_to_an_archived_device_is_an_error_on_device_id()
    {
        var device = await StoreDeviceAsync(archived: true);
        var tag = await StoreTagAsync(UniqueName());

        var errors = (await ValidateAsync(Body(tag.Name, device.Id, withDeviceId: true), tag.Id)).ToDictionary();

        Assert.Equal(["deviceId"], errors.Keys);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.21")]
    [Trait("Requirement", "SDS-CFG-45")]
    public async Task Update_with_a_device_id_that_is_not_a_guid_is_an_error_on_device_id()
    {
        var tag = await StoreTagAsync(UniqueName());
        var body = Body(tag.Name);
        body["deviceId"] = "not-a-guid";

        var errors = (await ValidateAsync(body, tag.Id)).ToDictionary();

        Assert.Equal(["deviceId"], errors.Keys);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.22")]
    [Trait("Requirement", "SDS-CFG-65")]
    public async Task Update_without_a_device_id_item_is_an_error_on_device_id()
    {
        var tag = await StoreTagAsync(UniqueName());

        var errors = (await ValidateAsync(Body(tag.Name), tag.Id)).ToDictionary();

        Assert.Equal(["deviceId"], errors.Keys);
        Assert.Equal([JsonItemChecks.Required], errors["deviceId"]);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.19")]
    [Trait("Requirement", "SDS-CFG-65")]
    public async Task Update_with_an_explicit_null_device_id_passes()
    {
        var device = await StoreDeviceAsync();
        var tag = await StoreTagAsync(UniqueName(), device.Id);

        Assert.True((await ValidateAsync(Body(tag.Name, deviceId: null, withDeviceId: true), tag.Id)).IsEmpty);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.17")]
    [Trait("Requirement", "SDS-CFG-65")]
    public async Task Create_without_a_device_id_item_passes()
    {
        Assert.True((await ValidateAsync(Body(UniqueName()), tagId: null)).IsEmpty);
    }
}
