namespace Scada.JobService.Jobs;

/// <summary>
/// Namespace prefixes of the BrowseNames in the object paths and method names of the method call requests.
/// </summary>
// SDS-JOB-168 — Namespace prefixes of OPC 40077 and OPC 40083
internal static class EuromapNamespaces
{
    /// <summary>Prefix of a BrowseName that OPC 40077 (IMM2MES) defines.</summary>
    public const string Imm2Mes = "http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#";

    /// <summary>Prefix of a BrowseName that OPC 40083 (GeneralTypes) defines.</summary>
    public const string GeneralTypes = "http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/#";
}
