namespace Scada.ManagementService.Contracts;

/// <summary>
/// JSON item names of a device configuration request, the camelCase names of the <see cref="DeviceDto"/> properties.
/// </summary>
// SDS-CFG-03, SDS-CFG-04 — camelCase item names of DeviceDto
internal static class DeviceItems
{
    /// <summary>Device name.</summary>
    public const string Name = "name";

    /// <summary>Device description.</summary>
    public const string Description = "description";

    /// <summary>Device type, an integer enum value.</summary>
    public const string DeviceType = "deviceType";

    /// <summary>Enabled flag.</summary>
    public const string IsEnabled = "isEnabled";

    /// <summary>Reconnect period in milliseconds.</summary>
    public const string ReconnectPeriod = "reconnectPeriod";

    /// <summary>Authentication mode, an integer enum value.</summary>
    public const string Authentication = "authentication";

    /// <summary>Credential reference.</summary>
    public const string CredentialId = "credentialId";

    /// <summary>Protocol settings as a JSON string.</summary>
    public const string Settings = "settings";
}
