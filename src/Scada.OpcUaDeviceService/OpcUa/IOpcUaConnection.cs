using Scada.Domain.Devices;
using Scada.Domain.Tags;

namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Session to one OPC UA server, as used by <see cref="OpcUaDeviceWorker"/>.
/// </summary>
// SDS-OPC-41, SDS-OPC-43 — Connection boundary driven by the worker
public interface IOpcUaConnection : IAsyncDisposable
{
    /// <summary>
    /// Raised when the device state changes.
    /// </summary>
    event Action<DeviceState>? StateChanged;

    /// <summary>
    /// Completes when the connection has ended and will not recover by itself.
    /// </summary>
    Task<ConnectionEndReason> Completion { get; }

    /// <summary>
    /// UTC time of the last notification or keep-alive message from the server, or of the last Connected state.
    /// </summary>
    // SDS-OPC-166, SDS-OPC-173 — Last server contact for the Bad timestamp
    DateTime LastServerContact { get; }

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

    /// <summary>
    /// Connects to the server and subscribes to the given tags.
    /// </summary>
    /// <param name="device">Device to connect to.</param>
    /// <param name="settings">OPC UA settings of the device.</param>
    /// <param name="tags">Active tags to monitor.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-OPC-62 — No identity parameter, the connection creates it
    Task ConnectAsync(Device device, OpcUaSettings settings, IReadOnlyList<Tag> tags, CancellationToken cancellationToken);

    /// <summary>
    /// Applies a new set of active tags on the existing subscription without reconnecting.
    /// </summary>
    /// <param name="tags">New active tags.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task ApplyTagsAsync(IReadOnlyList<Tag> tags, CancellationToken cancellationToken);

    /// <summary>
    /// Closes the session on the server and raises <see cref="StateChanged"/> with <see cref="DeviceState.Stopped"/>.
    /// Never throws for a close failure.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task CloseAsync(CancellationToken cancellationToken);
}
