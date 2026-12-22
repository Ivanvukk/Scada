using Scada.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Security;

namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// OPC UA specific device settings, stored as JSON in <see cref="Scada.Domain.Devices.Device.Settings"/>.
/// Tag addresses for OPC UA devices are NodeIds (e.g., "ns=2;s=Tank01.Level").
/// </summary>
// SDS-OPC-23 — No credential properties, Device.CredentialId is the only link
public sealed class OpcUaSettings
{
    /// <summary>
    /// Silence limit in milliseconds at or below which the settings are invalid.
    /// </summary>
    // SDS-OPC-267 — Lower bound of the silence limit
    internal const int MinSilenceLimit = 1000;

    /// <summary>
    /// Server endpoint URL (e.g., "opc.tcp://plc01:4840").
    /// </summary>
    public string EndpointUrl { get; set; } = string.Empty;

    /// <summary>
    /// Message security mode. The most secure matching endpoint is selected.
    /// </summary>
    // SDS-OPC-17 — Default security mode SignAndEncrypt
    public OpcUaSecurityMode SecurityMode { get; set; } = OpcUaSecurityMode.SignAndEncrypt;

    /// <summary>
    /// Interval in milliseconds at which the server sends subscription notifications.
    /// </summary>
    // SDS-OPC-18 — Default publishing interval 500 ms
    public int PublishingInterval { get; set; } = 500;

    /// <summary>
    /// Session timeout in milliseconds.
    /// </summary>
    // SDS-OPC-17 — Default session timeout 60000 ms
    public int SessionTimeout { get; set; } = 60000;

    /// <summary>
    /// Whether untrusted server certificates are accepted automatically.
    /// Use only for development.
    /// </summary>
    // SDS-OPC-17 — Auto-accept off by default
    public bool AutoAcceptUntrustedCertificates { get; set; }

    /// <summary>
    /// Whether a failed first discovery of a session fails the connection attempt, so the device reconnects.
    /// </summary>
    // SDS-CMP-173 — Reconnect on failed discovery, on by default
    public bool ReconnectOnFailedDiscovery { get; set; } = true;

    /// <summary>
    /// Longest time in milliseconds without a notification or keep-alive message from the server
    /// before the connection is treated as lost.
    /// </summary>
    // SDS-OPC-266 — Default silence limit 2000 ms
    public int SilenceLimit { get; set; } = 2000;

    /// <summary>
    /// Server queue size requested for every monitored item, or <c>null</c> for the server default.
    /// </summary>
    // SDS-OPC-258 — Device-wide monitored item queue size
    public uint? QueueSize { get; set; }

    /// <summary>
    /// Queue overflow policy requested for every monitored item: <c>true</c> discards the oldest value,
    /// <c>false</c> the newest, <c>null</c> keeps the server default.
    /// </summary>
    // SDS-OPC-259 — Device-wide monitored item overflow policy
    public bool? DiscardOldest { get; set; }

    /// <summary>
    /// Interface profile of the device, <see cref="InterfaceProfile.None"/> when not set.
    /// </summary>
    // SDS-CMP-01 — Interface profile, None when not set
    public InterfaceProfile InterfaceProfile { get; set; } = InterfaceProfile.None;

    /// <summary>
    /// Security policy of the secure channel, or <c>null</c> to keep the policy chosen with the endpoint.
    /// </summary>
    // SDS-EMAP-09 — Optional security policy, null keeps SDS-OPC-37
    public OpcUaSecurityPolicy? SecurityPolicy { get; set; }

    /// <summary>
    /// Checks the settings and returns all problems found.
    /// </summary>
    /// <returns>Validation errors; empty when the settings are valid.</returns>
    // SDS-OPC-08 — Endpoint scheme, publishing interval, and session timeout checks
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();

        if (!Uri.TryCreate(EndpointUrl, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("opc.tcp" or "https" or "opc.https" or "opc.wss"))
        {
            errors.Add($"EndpointUrl '{EndpointUrl}' is not a valid OPC UA URL (e.g., opc.tcp://host:4840).");
        }

        if (PublishingInterval <= 0)
        {
            errors.Add("PublishingInterval must be greater than 0.");
        }

        if (SessionTimeout <= 0)
        {
            errors.Add("SessionTimeout must be greater than 0.");
        }

        // SDS-OPC-09 — Security mode must be a defined value
        if (!Enum.IsDefined(SecurityMode))
        {
            errors.Add($"SecurityMode '{SecurityMode}' is not None, Sign, or SignAndEncrypt.");
        }

        // SDS-CMP-02 — Defined interface profile, error lists the enum names
        if (!Enum.IsDefined(InterfaceProfile))
        {
            errors.Add($"InterfaceProfile '{InterfaceProfile}' is not one of {string.Join(", ", Enum.GetNames<InterfaceProfile>())}.");
        }

        // SDS-EMAP-107 — Non-null security policy must be a defined value
        if (SecurityPolicy is { } policy && !Enum.IsDefined(policy))
        {
            errors.Add($"SecurityPolicy '{policy}' is not Basic256.");
        }

        // SDS-OPC-267 — Silence limit above the 1000 ms keep-alive interval
        if (SilenceLimit <= MinSilenceLimit)
        {
            errors.Add($"SilenceLimit must be greater than {MinSilenceLimit} ms.");
        }

        // SDS-OPC-270 — Silence limit above two publishing intervals
        if ((long)SilenceLimit <= 2L * PublishingInterval)
        {
            errors.Add("SilenceLimit must be greater than 2 x PublishingInterval.");
        }

        return errors;
    }
}
