using System.Text.Json;
using System.Xml.Linq;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Deployment;

public sealed class ShippedFilesTests
{
    private const string ProjectFile = "src/Scada.OpcUaDeviceService/Scada.OpcUaDeviceService.csproj";
    private const string Manifest = "deploy/opcua-device-service/opcua-device.yaml";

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
    [Trait("Requirement", "SDS-OPC-146")]
    public void Deployment_restarts_on_failed_liveness_only()
    {
        var manifest = RepoFiles.Read(Manifest);

        Assert.Matches(@"livenessProbe:\s+httpGet:\s+path: /health/live", manifest);
        Assert.Matches(@"readinessProbe:\s+httpGet:\s+path: /health/ready", manifest);
        Assert.DoesNotMatch(@"livenessProbe:\s+httpGet:\s+path: /health/ready", manifest);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-07.5")]
    [Trait("Requirement", "FDS-OPC-08.6")]
    [Trait("Requirement", "SDS-OPC-49")]
    [Trait("Requirement", "SDS-OPC-50")]
    public void Deployment_keeps_the_pki_on_a_per_device_volume_with_a_fixed_host_name()
    {
        var manifest = RepoFiles.Read(Manifest);

        Assert.Matches(@"kind: PersistentVolumeClaim\s+metadata:\s+name: opcua-device-01-pki", manifest);
        Assert.Matches(@"name: OpcUa__PkiRoot\s+value: /var/lib/scada/pki", manifest);
        Assert.Matches(@"mountPath: /var/lib/scada/pki", manifest);
        Assert.Matches(@"claimName: opcua-device-01-pki", manifest);
        Assert.Matches(@"\n\s+hostname: opcua-device-01\n", manifest);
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
