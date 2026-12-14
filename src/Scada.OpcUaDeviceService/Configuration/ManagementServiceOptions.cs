namespace Scada.OpcUaDeviceService.Configuration;

/// <summary>
/// ManagementService connection settings, bound from section <c>ManagementService</c>.
/// </summary>
public sealed class ManagementServiceOptions
{
    /// <summary>
    /// Configuration section name.
    /// </summary>
    public const string SectionName = "ManagementService";

    /// <summary>
    /// HTTPS base URL of ManagementService, for example set by environment variable <c>ManagementService__BaseUrl</c>.
    /// </summary>
    // SDS-OPC-02 — Base URL from ManagementService:BaseUrl
    public Uri? BaseUrl { get; set; }
}
