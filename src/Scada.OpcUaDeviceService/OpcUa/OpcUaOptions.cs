namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Service-wide OPC UA client settings from configuration section <c>OpcUa</c>.
/// </summary>
public sealed class OpcUaOptions
{
    /// <summary>
    /// Configuration section name.
    /// </summary>
    public const string SectionName = "OpcUa";

    /// <summary>
    /// Default PKI root, relative to the content root.
    /// </summary>
    public const string DefaultPkiRoot = "pki";

    /// <summary>
    /// Root directory of the OPC UA certificate stores. A relative path is resolved against the content root.
    /// </summary>
    // SDS-OPC-48 — PKI root from OpcUa:PkiRoot
    public string? PkiRoot { get; set; }

    /// <summary>
    /// Returns the absolute PKI root.
    /// </summary>
    /// <param name="contentRootPath">Content root of the host.</param>
    /// <returns><see cref="PkiRoot"/> resolved against <paramref name="contentRootPath"/>, or <c>pki</c> under it.</returns>
    // SDS-OPC-48 — Default pki under ContentRootPath
    public string ResolvePkiRoot(string contentRootPath)
        => Path.Combine(contentRootPath, string.IsNullOrWhiteSpace(PkiRoot) ? DefaultPkiRoot : PkiRoot);
}
