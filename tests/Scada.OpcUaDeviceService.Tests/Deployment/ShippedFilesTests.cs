using System.Text.Json;
using System.Xml.Linq;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Deployment;

public sealed class ShippedFilesTests
{
    private const string ProjectFile = "src/Scada.OpcUaDeviceService/Scada.OpcUaDeviceService.csproj";
    private const string ComposeFile = "deploy/opcua-device-service/compose.yaml";

    private static string Property(string name)
        => XDocument.Parse(RepoFiles.Read(ProjectFile)).Descendants(name).Single().Value;

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.3")]
    [Trait("Requirement", "SDS-OPC-142")]
    public void Opc_ua_stack_logs_only_warnings_and_above()
    {
        using var settings = JsonDocument.Parse(RepoFiles.Read("src/Scada.OpcUaDeviceService/appsettings.json"));

        Assert.Equal("Warning", settings.RootElement.GetProperty("Logging").GetProperty("LogLevel").GetProperty("Opc.Ua").GetString());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-02.13")]
    [Trait("Requirement", "SDS-OPC-270")]
    public void Shipped_device_settings_are_valid()
    {
        using var settings = JsonDocument.Parse(RepoFiles.Read("src/Scada.OpcUaDeviceService/appsettings.json"));
        var device = settings.RootElement.GetProperty("Device").GetProperty("Settings");

        var parsed = Scada.Domain.Devices.DeviceSettingsSerializer.Deserialize<Scada.OpcUaDeviceService.OpcUa.OpcUaSettings>(
            new Scada.Domain.Devices.Device { DeviceType = Scada.Domain.Devices.DeviceType.OpcUa, Settings = device.GetRawText() });

        Assert.Empty(parsed.Validate());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-22.2")]
    [Trait("Requirement", "SDS-OPC-155")]
    [Trait("Requirement", "SDS-OPC-245")]
    public void Container_image_is_scada_opcua_device_service_on_a_patched_dotnet_10_runtime()
    {
        Assert.Equal("scada/opcua-device-service", Property("ContainerRepository"));
        var image = Property("ContainerBaseImage");
        Assert.StartsWith("mcr.microsoft.com/dotnet/aspnet:10.0.", image);
        Assert.True(int.Parse(image.Split('.')[^1]) >= 16, image);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-22.6")]
    [Trait("Requirement", "FDS-OPC-22.11")]
    [Trait("Requirement", "SDS-OPC-159")]
    public void Server_garbage_collection_is_off()
    {
        Assert.Equal("false", Property("ServerGarbageCollection"));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.2")]
    [Trait("Requirement", "FDS-OPC-22.2")]
    [Trait("Requirement", "SDS-OPC-246")]
    public void System_text_json_is_pinned_to_11_0_1()
    {
        var reference = XDocument.Parse(RepoFiles.Read(ProjectFile)).Descendants("PackageReference")
            .Single(p => (string?)p.Attribute("Include") == "System.Text.Json");

        Assert.Equal("11.0.1", (string?)reference.Attribute("Version"));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.6")]
    [Trait("Requirement", "SDS-OPC-337")]
    [Trait("Requirement", "SDS-OPC-338")]
    public void Compose_healthcheck_runs_the_liveness_probe_and_nothing_references_readiness()
    {
        var compose = RepoFiles.Read(ComposeFile);

        Assert.Matches(@"\n    healthcheck:\n      test: \[""CMD"", ""dotnet"", ""/app/Scada\.HealthProbe\.dll""\]\n", compose);
        Assert.DoesNotContain("/health/ready", compose);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.6")]
    [Trait("Requirement", "SDS-OPC-340")]
    public void Compose_healthcheck_keeps_the_default_timings()
    {
        var compose = RepoFiles.Read(ComposeFile);

        foreach (var key in new[] { "interval:", "timeout:", "retries:", "start_period:", "start_interval:" })
        {
            Assert.DoesNotContain(key, compose);
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.5")]
    [Trait("Requirement", "SDS-OPC-341")]
    public void Compose_service_stops_with_a_grace_period_of_30_s()
    {
        Assert.Matches(@"\n    stop_grace_period: 30s\n", RepoFiles.Read(ComposeFile));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-07.5")]
    [Trait("Requirement", "FDS-OPC-08.6")]
    [Trait("Requirement", "SDS-OPC-49")]
    [Trait("Requirement", "SDS-OPC-50")]
    [Trait("Requirement", "SDS-OPC-342")]
    public void Compose_keeps_the_pki_on_a_per_device_named_volume_with_a_fixed_host_name()
    {
        var compose = RepoFiles.Read(ComposeFile);

        Assert.Matches(@"\n  opcua-device-01:\n    image: scada/opcua-device-service:", compose);
        Assert.Matches(@"\n    hostname: opcua-device-01\n", compose);
        Assert.Matches(@"\n      OpcUa__PkiRoot: /home/app/pki\n", compose);
        Assert.Matches(@"\n      - opcua-device-01-pki:/home/app\n", compose);
        Assert.Matches(@"\nvolumes:\n(  #.*\n)?  opcua-device-01-pki:\n", compose);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-01.2")]
    [Trait("Requirement", "FDS-OPC-15.1")]
    [Trait("Requirement", "SDS-OPC-02")]
    [Trait("Requirement", "SDS-OPC-03")]
    [Trait("Requirement", "SDS-OPC-248")]
    public void Compose_takes_device_id_management_url_and_broker_uri_from_placeholders()
    {
        var compose = RepoFiles.Read(ComposeFile);

        // No value in the file: each comes from the environment or an env file that is not committed.
        Assert.Matches(@"\n      Device__Id: \$\{OPCUA_DEVICE_01_ID:\?", compose);
        Assert.Matches(@"\n      ManagementService__BaseUrl: \$\{MANAGEMENT_SERVICE_BASE_URL:\?", compose);
        Assert.Matches(@"\n      RabbitMq__Uri: \$\{RABBITMQ_URI:\?", compose);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.7")]
    [Trait("Requirement", "SDS-CMP-212")]
    public void Alarm_store_connection_string_comes_from_a_compose_placeholder_and_never_from_appsettings()
    {
        Assert.Matches(@"\n      ConnectionStrings__AlarmStore: \$\{ALARM_STORE_CONNECTION_STRING:\?", RepoFiles.Read(ComposeFile));
        foreach (var file in new[] { "appsettings.json", "appsettings.Development.json" })
        {
            Assert.DoesNotContain("ConnectionStrings", RepoFiles.Read("src/Scada.OpcUaDeviceService/" + file));
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.12")]
    [Trait("Requirement", "SDS-CMP-189")]
    public void Event_store_connection_string_comes_from_a_compose_placeholder_and_never_from_appsettings()
    {
        Assert.Matches(@"\n      ConnectionStrings__EventStore: \$\{EVENT_STORE_CONNECTION_STRING:\?", RepoFiles.Read(ComposeFile));
        foreach (var file in new[] { "appsettings.json", "appsettings.Development.json" })
        {
            Assert.DoesNotContain("ConnectionStrings", RepoFiles.Read("src/Scada.OpcUaDeviceService/" + file));
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "FDS-OPC-14.7")]
    [Trait("Requirement", "SDS-OPC-269")]
    public void Byte_is_documented_as_unsigned_0_to_255()
    {
        var source = RepoFiles.Read("src/Scada.Domain/Tags/DataType.cs");

        Assert.Contains("8-bit unsigned (<c>System.Byte</c>, 0 to 255)", source);
        Assert.DoesNotContain("8-bit signed", source);
    }
}
