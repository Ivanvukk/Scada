using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.OpcUa;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// One tag of a test device.
/// </summary>
internal sealed record TestTag(
    string Name,
    string Address,
    DataType DataType,
    TagType TagType = TagType.Input,
    bool IsEnabled = true,
    int ScanRate = 100,
    double Deadband = 0)
{
    /// <summary>Tag id, new per test.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();
}

/// <summary>
/// Device and tag configuration of one test, written as the per-test JSON file (FDS-OPC-01.7).
/// Defaults are the standard device settings of the OPC UA integration test plan.
/// </summary>
internal sealed class TestDeviceConfiguration
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>Device id, new per test.</summary>
    public Guid DeviceId { get; } = Guid.NewGuid();

    /// <summary>Device name. The session is named <c>Scada.{DeviceName}</c>.</summary>
    public string DeviceName { get; init; } = "ItDevice";

    /// <summary>Endpoint URL, by default OPC PLC through Toxiproxy.</summary>
    public required string EndpointUrl { get; init; }

    /// <summary>Security mode.</summary>
    public OpcUaSecurityMode SecurityMode { get; init; } = OpcUaSecurityMode.SignAndEncrypt;

    /// <summary>Authentication mode.</summary>
    public DeviceAuthentication Authentication { get; init; } = DeviceAuthentication.None;

    /// <summary>Publishing interval in ms.</summary>
    public int PublishingInterval { get; init; } = 100;

    /// <summary>Session timeout in ms.</summary>
    public int SessionTimeout { get; init; } = 10000;

    /// <summary>Reconnect period in ms.</summary>
    public int ReconnectPeriod { get; init; } = 500;

    /// <summary>Silence limit in ms.</summary>
    public int SilenceLimit { get; init; } = 1500;

    /// <summary>Auto-accept of untrusted server certificates. Off, so the trusted store decides.</summary>
    public bool AutoAcceptUntrustedCertificates { get; init; }

    /// <summary>Tags of the device.</summary>
    public IReadOnlyList<TestTag> Tags { get; init; } = [];

    /// <summary>Writes the JSON file with the sections <c>Device</c>, <c>Device:Settings</c>, <c>Tags</c>, <c>OpcUa</c>, and <c>Logging</c>.</summary>
    /// <param name="path">File to write.</param>
    /// <param name="pkiRoot">Per-test PKI root.</param>
    public void Write(string path, string pkiRoot)
    {
        var tags = new JsonArray();
        foreach (var tag in Tags)
        {
            tags.Add(new JsonObject
            {
                ["Id"] = tag.Id,
                ["Name"] = tag.Name,
                ["TagType"] = tag.TagType.ToString(),
                ["DataType"] = tag.DataType.ToString(),
                ["Address"] = tag.Address,
                ["ScanRate"] = tag.ScanRate,
                ["Deadband"] = tag.Deadband,
                ["IsEnabled"] = tag.IsEnabled
            });
        }

        var root = new JsonObject
        {
            ["Logging"] = new JsonObject
            {
                ["LogLevel"] = new JsonObject
                {
                    ["Default"] = "Information",
                    ["Opc.Ua"] = "Warning"
                }
            },
            ["OpcUa"] = new JsonObject { ["PkiRoot"] = pkiRoot },
            ["Device"] = new JsonObject
            {
                ["Id"] = DeviceId,
                ["Name"] = DeviceName,
                ["DeviceType"] = DeviceType.OpcUa.ToString(),
                ["IsEnabled"] = true,
                ["ReconnectPeriod"] = ReconnectPeriod,
                ["Authentication"] = Authentication.ToString(),
                ["Settings"] = new JsonObject
                {
                    ["EndpointUrl"] = EndpointUrl,
                    ["SecurityMode"] = SecurityMode.ToString(),
                    ["PublishingInterval"] = PublishingInterval,
                    ["SessionTimeout"] = SessionTimeout,
                    ["SilenceLimit"] = SilenceLimit,
                    ["AutoAcceptUntrustedCertificates"] = AutoAcceptUntrustedCertificates
                }
            },
            ["Tags"] = tags
        };

        File.WriteAllText(path, root.ToJsonString(JsonOptions));
    }
}
