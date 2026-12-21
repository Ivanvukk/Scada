using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.OpcUa.Security;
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

    /// <summary>Data access of the tag, read-write unless a test says otherwise.</summary>
    public DataAccess DataAccess { get; init; } = DataAccess.ReadWrite;

    /// <summary>Raw range minimum, for scaling.</summary>
    public double? RawMin { get; init; }

    /// <summary>Raw range maximum, for scaling.</summary>
    public double? RawMax { get; init; }

    /// <summary>Scaled range minimum, for scaling.</summary>
    public double? ScaledMin { get; init; }

    /// <summary>Scaled range maximum, for scaling.</summary>
    public double? ScaledMax { get; init; }
}

/// <summary>
/// Device and tag configuration of one test, written as the per-test JSON file (FDS-OPC-01.7).
/// Defaults are the standard device settings of the OPC UA integration test plan.
/// </summary>
internal sealed record TestDeviceConfiguration
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>Device id, new per test. A copy made with <c>with</c> keeps it.</summary>
    public Guid DeviceId { get; init; } = Guid.NewGuid();

    /// <summary>Device name. The session is named <c>Scada.{DeviceName}</c>.</summary>
    public string DeviceName { get; init; } = "ItDevice";

    /// <summary>Device type, OPC UA unless a test says otherwise.</summary>
    public DeviceType DeviceType { get; init; } = DeviceType.OpcUa;

    /// <summary>Whether the device is enabled.</summary>
    public bool IsEnabled { get; init; } = true;

    /// <summary>Credential reference into the secret store, for UserName and Certificate authentication.</summary>
    public Guid? CredentialId { get; init; }

    /// <summary>Extra entries of <c>Device:Settings</c>, for example a credential placed where it must not be read from.</summary>
    public IReadOnlyDictionary<string, string> ExtraSettings { get; init; } = new Dictionary<string, string>();

    /// <summary>Whether the file holds the <c>Device</c> section. Off makes a configuration load fail.</summary>
    public bool IncludeDevice { get; init; } = true;

    /// <summary>Log level of the OPC UA SDK categories (<c>Opc.Ua</c>). Null leaves it to the shipped appsettings.</summary>
    public string? OpcUaLogLevel { get; init; } = "Warning";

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
            var json = new JsonObject
            {
                ["Id"] = tag.Id,
                ["Name"] = tag.Name,
                ["TagType"] = tag.TagType.ToString(),
                ["DataAccess"] = tag.DataAccess.ToString(),
                ["DataType"] = tag.DataType.ToString(),
                ["Address"] = tag.Address,
                ["ScanRate"] = tag.ScanRate,
                ["Deadband"] = tag.Deadband,
                ["IsEnabled"] = tag.IsEnabled
            };
            if (tag.RawMin is not null)
            {
                json["RawMin"] = tag.RawMin;
                json["RawMax"] = tag.RawMax;
                json["ScaledMin"] = tag.ScaledMin;
                json["ScaledMax"] = tag.ScaledMax;
            }

            tags.Add(json);
        }

        var settings = Settings();
        var device = new JsonObject
        {
            ["Id"] = DeviceId,
            ["Name"] = DeviceName,
            ["DeviceType"] = DeviceType.ToString(),
            ["IsEnabled"] = IsEnabled,
            ["ReconnectPeriod"] = ReconnectPeriod,
            ["Authentication"] = Authentication.ToString(),
            ["Settings"] = settings
        };
        if (CredentialId is { } credentialId)
        {
            device["CredentialId"] = credentialId;
        }

        var logLevels = new JsonObject { ["Default"] = "Information" };
        if (OpcUaLogLevel is not null)
        {
            logLevels["Opc.Ua"] = OpcUaLogLevel;
        }

        var root = new JsonObject
        {
            ["Logging"] = new JsonObject { ["LogLevel"] = logLevels },
            ["OpcUa"] = new JsonObject { ["PkiRoot"] = pkiRoot },
            ["Tags"] = tags
        };
        if (IncludeDevice)
        {
            root["Device"] = device;
        }

        File.WriteAllText(path, root.ToJsonString(JsonOptions));
    }

    /// <summary>
    /// Returns the body of ManagementService's configuration endpoint for this device (ADR-0002 sections 1 and 5):
    /// camelCase fields, enums as integers, and <c>device.settings</c> as a JSON string.
    /// </summary>
    public string ManagementServiceDocument()
    {
        var tags = new JsonArray();
        foreach (var tag in Tags)
        {
            tags.Add(new JsonObject
            {
                ["id"] = tag.Id,
                ["name"] = tag.Name,
                ["tagType"] = (int)tag.TagType,
                ["dataAccess"] = (int)tag.DataAccess,
                ["dataType"] = (int)tag.DataType,
                ["deviceId"] = DeviceId,
                ["address"] = tag.Address,
                ["rawMin"] = tag.RawMin,
                ["rawMax"] = tag.RawMax,
                ["scaledMin"] = tag.ScaledMin,
                ["scaledMax"] = tag.ScaledMax,
                ["scanRate"] = tag.ScanRate,
                ["deadband"] = tag.Deadband,
                ["isEnabled"] = tag.IsEnabled
            });
        }

        var device = new JsonObject
        {
            ["id"] = DeviceId,
            ["name"] = DeviceName,
            ["deviceType"] = (int)DeviceType,
            ["isEnabled"] = IsEnabled,
            ["reconnectPeriod"] = ReconnectPeriod,
            ["authentication"] = (int)Authentication,
            ["credentialId"] = CredentialId,
            ["settings"] = Settings().ToJsonString()
        };

        return new JsonObject { ["device"] = device, ["tags"] = tags }.ToJsonString();
    }

    /// <summary>The OPC UA settings of the device, with <see cref="ExtraSettings"/>.</summary>
    private JsonObject Settings()
    {
        var settings = new JsonObject
        {
            ["EndpointUrl"] = EndpointUrl,
            ["SecurityMode"] = SecurityMode.ToString(),
            ["PublishingInterval"] = PublishingInterval,
            ["SessionTimeout"] = SessionTimeout,
            ["SilenceLimit"] = SilenceLimit,
            ["AutoAcceptUntrustedCertificates"] = AutoAcceptUntrustedCertificates
        };
        foreach (var (key, value) in ExtraSettings)
        {
            settings[key] = value;
        }

        return settings;
    }
}
