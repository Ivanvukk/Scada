using Scada.Domain.Tags;

namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Write part of an OPC UA connection, as used by the write path.
/// </summary>
// SDS-OPC-358 — Narrow write interface of the connection
public interface IOpcUaTagWriter
{
    /// <summary>
    /// Built-in server data type of each Output tag whose DataType attribute was read, by tag id.
    /// </summary>
    // SDS-OPC-114 — Cached Output data types for the write conversion
    IReadOnlyDictionary<Guid, Opc.Ua.BuiltInType> OutputDataTypes { get; }

    /// <summary>
    /// Writes one value to the Value attribute of a tag's node with exactly one Write service call.
    /// </summary>
    /// <param name="tag">Output tag to write.</param>
    /// <param name="value">Value converted to the tag's server data type.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The status code the server returned for the write.</returns>
    // SDS-OPC-107 — Write service call for one tag
    Task<Opc.Ua.StatusCode> WriteAsync(Tag tag, Opc.Ua.Variant value, CancellationToken cancellationToken);
}
