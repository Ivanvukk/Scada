using Opc.Ua;

namespace Scada.OpcUaDeviceService.OpcUa.Companion;

/// <summary>
/// NodeIds of OPC 10000-100 (DI) that every companion profile and the browse path resolution share.
/// NodeIds carry the namespace URI, never an index.
/// </summary>
// SDS-CMP-111 — DI constants shared by every companion profile
internal static class DiIds
{
    /// <summary>Namespace URI of OPC 10000-100 (DI).</summary>
    internal const string DiNamespace = "http://opcfoundation.org/UA/DI/";

    /// <summary>The DI DeviceSet object.</summary>
    // SDS-CMP-28, SDS-CMP-22 — DI DeviceSet object, parent of the Interfaces
    internal static readonly ExpandedNodeId DeviceSet = ExpandedNodeId.Parse("nsu=" + DiNamespace + ";i=5001");
}
