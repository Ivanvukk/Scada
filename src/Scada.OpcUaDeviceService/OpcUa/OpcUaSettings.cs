namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// OPC UA specific device settings, stored as JSON in <see cref="Scada.Domain.Devices.Device.Settings"/>.
/// Tag addresses for OPC UA devices are NodeIds (e.g., "ns=2;s=Tank01.Level").
/// </summary>
// SDS-OPC-23 — No credential properties, Device.CredentialId is the only link
public sealed class OpcUaSettings
{
    /// <summary>
    /// Server endpoint URL (e.g., "opc.tcp://plc01:4840").
    /// </summary>
    public string EndpointUrl { get; set; } = string.Empty;

    /// <summary>
    /// Message security mode. The most secure matching endpoint is selected.
    /// </summary>
    public OpcUaSecurityMode SecurityMode { get; set; } = OpcUaSecurityMode.SignAndEncrypt;

    /// <summary>
    /// Interval in milliseconds at which the server sends subscription notifications.
    /// </summary>
    public int PublishingInterval { get; set; } = 1000;

    /// <summary>
    /// Session timeout in milliseconds.
    /// </summary>
    public int SessionTimeout { get; set; } = 60000;

    /// <summary>
    /// Whether untrusted server certificates are accepted automatically.
    /// Use only for development.
    /// </summary>
    public bool AutoAcceptUntrustedCertificates { get; set; }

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
    /// Checks the settings and returns all problems found.
    /// </summary>
    /// <returns>Validation errors; empty when the settings are valid.</returns>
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

        return errors;
    }
}
