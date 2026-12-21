using System.Text.Json.Nodes;
using System.Text.Json;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.ManagementService.Contracts;

namespace Scada.ManagementService.Tests.Contracts;

public sealed class ConfigurationMapperTests
{
    [Fact]
    [Trait("Requirement", "FDS-CFG-01.9")]
    [Trait("Requirement", "SDS-CFG-28")]
    public void Omitted_items_hold_the_defaults_of_a_new_device()
    {
        var device = ConfigurationMapper.ToDevice(JsonNode.Parse("""{ "name": "PLC_01", "deviceType": 1, "settings": "{\"a\":1}" }""")!.AsObject());

        Assert.Equal("PLC_01", device.Name);
        Assert.Equal(DeviceType.OpcUa, device.DeviceType);
        Assert.Equal("{\"a\":1}", device.Settings);
        Assert.Equal(string.Empty, device.Description);
        Assert.True(device.IsEnabled);
        Assert.Equal(5000, device.ReconnectPeriod);
        Assert.Equal(DeviceAuthentication.None, device.Authentication);
        Assert.Null(device.CredentialId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-01.1")]
    [Trait("Requirement", "SDS-CFG-28")]
    public void Every_present_item_is_copied()
    {
        var credentialId = Guid.NewGuid();
        var body = new JsonObject
        {
            ["name"] = "PLC_02",
            ["description"] = "Press",
            ["deviceType"] = 2,
            ["isEnabled"] = false,
            ["reconnectPeriod"] = 250,
            ["authentication"] = 1,
            ["credentialId"] = credentialId.ToString(),
            ["settings"] = "{}",
        };

        var device = ConfigurationMapper.ToDevice(JsonNode.Parse(body.ToJsonString())!.AsObject());

        Assert.Equal("PLC_02", device.Name);
        Assert.Equal("Press", device.Description);
        Assert.Equal(DeviceType.Modbus, device.DeviceType);
        Assert.False(device.IsEnabled);
        Assert.Equal(250, device.ReconnectPeriod);
        Assert.Equal(DeviceAuthentication.UserName, device.Authentication);
        Assert.Equal(credentialId, device.CredentialId);
        Assert.Equal("{}", device.Settings);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-01.7")]
    [Trait("Requirement", "SDS-CFG-14")]
    [Trait("Requirement", "SDS-CFG-28")]
    public void Request_id_is_ignored_and_a_new_version_7_id_is_assigned()
    {
        var requestId = Guid.NewGuid();
        var device = ConfigurationMapper.ToDevice(new JsonObject { ["id"] = requestId.ToString(), ["name"] = "x" });

        Assert.NotEqual(requestId, device.Id);
        Assert.Equal(7, device.Id.Version);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-01.2")]
    [Trait("Requirement", "SDS-CFG-04")]
    [Trait("Requirement", "SDS-CFG-05")]
    public void Dto_carries_id_and_every_configuration_field()
    {
        var device = new Device
        {
            Name = "PLC_03",
            Description = "Oven",
            DeviceType = DeviceType.OpcUa,
            IsEnabled = false,
            ReconnectPeriod = 1000,
            Authentication = DeviceAuthentication.Certificate,
            CredentialId = Guid.NewGuid(),
            Settings = "{\"endpointUrl\":\"opc.tcp://plc:4840\"}",
        };

        var dto = ConfigurationMapper.ToDto(device);

        Assert.Equal(
            new DeviceDto(device.Id, "PLC_03", "Oven", DeviceType.OpcUa, false, 1000, DeviceAuthentication.Certificate, device.CredentialId,
                device.Settings),
            dto);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-01.8")]
    [Trait("Requirement", "FDS-CFG-01.7")]
    [Trait("Requirement", "SDS-CFG-17")]
    public void Copy_replaces_every_configuration_field_and_keeps_entity_fields()
    {
        var stored = new Device { Name = "old", Description = "old", CredentialId = Guid.NewGuid(), Settings = "{\"x\":1}" };
        var (id, createdAt) = (stored.Id, stored.CreatedAt);
        var source = new Device
        {
            Name = "new",
            Description = "new",
            DeviceType = DeviceType.Modbus,
            IsEnabled = false,
            ReconnectPeriod = 42,
            Authentication = DeviceAuthentication.UserName,
            CredentialId = null,
            Settings = "{}",
        };

        ConfigurationMapper.CopyConfiguration(source, stored);

        Assert.Equal(ConfigurationMapper.ToDto(source) with { Id = id }, ConfigurationMapper.ToDto(stored));
        Assert.Equal(createdAt, stored.CreatedAt);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.2")]
    [Trait("Requirement", "SDS-CFG-05")]
    [Trait("Requirement", "SDS-CFG-30")]
    public void Tag_dto_carries_id_device_id_and_every_configuration_field()
    {
        var tag = new Tag
        {
            DeviceId = Guid.NewGuid(),
            Name = "TANK_01_LEVEL",
            Description = "Level",
            TagType = TagType.Output,
            DataAccess = DataAccess.ReadOnly,
            DataType = DataType.Double,
            Address = "ns=2;s=Level",
            EngineeringUnit = "m",
            RawMin = 0,
            RawMax = 4095,
            ScaledMin = -1.5,
            ScaledMax = 10,
            DecimalPlaces = 3,
            ScanRate = 250,
            Deadband = 0.5,
            IsEnabled = false,
            CurrentValue = "1.0",
            AlarmEnabled = true,
        };

        var dto = ConfigurationMapper.ToDto(tag);

        Assert.Equal(
            new TagDto(tag.Id, tag.DeviceId, "TANK_01_LEVEL", "Level", TagType.Output, DataAccess.ReadOnly, DataType.Double, "ns=2;s=Level", "m",
                0, 4095, -1.5, 10, 3, 250, 0.5, false),
            dto);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.17")]
    [Trait("Requirement", "SDS-CFG-58")]
    public void Tag_dto_of_a_tag_without_a_device_has_a_null_device_id()
    {
        Assert.Null(ConfigurationMapper.ToDto(new Tag()).DeviceId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-07.4")]
    [Trait("Requirement", "SDS-CFG-30")]
    public void Tag_dto_items_are_named_after_the_tag_properties_in_camel_case()
    {
        var json = JsonSerializer.SerializeToNode(ConfigurationMapper.ToDto(new Tag()), new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AsObject();

        Assert.Equal(
            ["id", "deviceId", "name", "description", "tagType", "dataAccess", "dataType", "address", "engineeringUnit", "rawMin", "rawMax",
                "scaledMin", "scaledMax", "decimalPlaces", "scanRate", "deadband", "isEnabled"],
            json.Select(p => p.Key));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.13")]
    [Trait("Requirement", "SDS-CFG-48")]
    public void Omitted_items_hold_the_defaults_of_a_new_tag()
    {
        var tag = ConfigurationMapper.ToTag(
            JsonNode.Parse("""{ "name": "T1", "tagType": 1, "dataType": 3, "address": "40001" }""")!.AsObject());

        Assert.Equal("T1", tag.Name);
        Assert.Equal(TagType.Output, tag.TagType);
        Assert.Equal(DataType.Int32, tag.DataType);
        Assert.Equal("40001", tag.Address);
        Assert.Null(tag.DeviceId);
        Assert.Equal(string.Empty, tag.Description);
        Assert.Equal(DataAccess.ReadWrite, tag.DataAccess);
        Assert.Equal(string.Empty, tag.EngineeringUnit);
        Assert.Null(tag.RawMin);
        Assert.Null(tag.RawMax);
        Assert.Null(tag.ScaledMin);
        Assert.Null(tag.ScaledMax);
        Assert.Equal(2, tag.DecimalPlaces);
        Assert.Equal(1000, tag.ScanRate);
        Assert.Equal(0.0, tag.Deadband);
        Assert.True(tag.IsEnabled);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.13")]
    [Trait("Requirement", "SDS-CFG-48")]
    public void Every_present_tag_item_is_copied()
    {
        var deviceId = Guid.NewGuid();
        var body = new JsonObject
        {
            ["deviceId"] = deviceId.ToString(),
            ["name"] = "TANK_01_LEVEL",
            ["description"] = "Level",
            ["tagType"] = 2,
            ["dataAccess"] = 0,
            ["dataType"] = 6,
            ["address"] = "ns=2;s=Level",
            ["engineeringUnit"] = "m",
            ["rawMin"] = 0,
            ["rawMax"] = 4095,
            ["scaledMin"] = -1.5,
            ["scaledMax"] = 10,
            ["decimalPlaces"] = 3,
            ["scanRate"] = 250,
            ["deadband"] = 0.5,
            ["isEnabled"] = false,
        };

        var tag = ConfigurationMapper.ToTag(JsonNode.Parse(body.ToJsonString())!.AsObject());

        Assert.Equal(
            new TagDto(tag.Id, deviceId, "TANK_01_LEVEL", "Level", TagType.Calculated, DataAccess.ReadOnly, DataType.Double, "ns=2;s=Level", "m",
                0, 4095, -1.5, 10, 3, 250, 0.5, false),
            ConfigurationMapper.ToDto(tag));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.19")]
    [Trait("Requirement", "FDS-CFG-02.10")]
    [Trait("Requirement", "SDS-CFG-48")]
    public void Explicit_null_device_id_and_null_ranges_are_copied_and_the_request_id_is_ignored()
    {
        var requestId = Guid.NewGuid();
        var tag = ConfigurationMapper.ToTag(JsonNode.Parse(
            $$"""{ "id": "{{requestId}}", "deviceId": null, "name": "T1", "tagType": 0, "dataType": 0, "address": "a", "rawMin": null }""")!.AsObject());

        Assert.Null(tag.DeviceId);
        Assert.Null(tag.RawMin);
        Assert.NotEqual(requestId, tag.Id);
        Assert.Equal(7, tag.Id.Version);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.18")]
    [Trait("Requirement", "FDS-CFG-01.9")]
    [Trait("Requirement", "SDS-CFG-76")]
    public void Null_optional_device_items_hold_the_defaults_of_a_new_device()
    {
        var device = ConfigurationMapper.ToDevice(JsonNode.Parse(
            """{ "name": "PLC_01", "deviceType": 1, "settings": "{}", "description": null, "isEnabled": null, "reconnectPeriod": null, "authentication": null, "credentialId": null }""")!.AsObject());

        Assert.Equal(string.Empty, device.Description);
        Assert.True(device.IsEnabled);
        Assert.Equal(5000, device.ReconnectPeriod);
        Assert.Equal(DeviceAuthentication.None, device.Authentication);
        Assert.Null(device.CredentialId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.18")]
    [Trait("Requirement", "FDS-CFG-02.13")]
    [Trait("Requirement", "SDS-CFG-76")]
    public void Null_optional_tag_items_hold_the_defaults_of_a_new_tag()
    {
        var tag = ConfigurationMapper.ToTag(JsonNode.Parse(
            """
            { "name": "T1", "tagType": 0, "dataType": 0, "address": "a", "description": null, "dataAccess": null, "engineeringUnit": null,
              "decimalPlaces": null, "scanRate": null, "deadband": null, "isEnabled": null, "scaledMax": null }
            """)!.AsObject());

        Assert.Equal(string.Empty, tag.Description);
        Assert.Equal(DataAccess.ReadWrite, tag.DataAccess);
        Assert.Equal(string.Empty, tag.EngineeringUnit);
        Assert.Equal(2, tag.DecimalPlaces);
        Assert.Equal(1000, tag.ScanRate);
        Assert.Equal(0.0, tag.Deadband);
        Assert.True(tag.IsEnabled);
        Assert.Null(tag.ScaledMax);
    }
}
