using Scada.Domain.Devices;
using Scada.Domain.Tags;

namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Session to one OPC UA server, as used by <see cref="OpcUaDeviceWorker"/>.
/// </summary>
// SDS-OPC-41, SDS-OPC-43, SDS-OPC-358 — Connection boundary driven by the worker
public interface IOpcUaConnection : IOpcUaTagWriter, IAsyncDisposable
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
    /// The open session, or <c>null</c> before a connect and after a close.
    /// </summary>
    // SDS-CMP-72 — Session for the method call
    Opc.Ua.Client.ISession? Session { get; }

    /// <summary>
    /// Finds the facet that owns the first object of an object path and that the server of the session does not list.
    /// </summary>
    /// <param name="objectPath">Parsed object path below an Interface.</param>
    /// <returns>The missing facet, or <c>null</c> when the object needs none, the server lists it, or there is no companion session.</returns>
    // SDS-CMP-227 — Missing facet of the companion session
    internal Companion.ProfileFacet? MissingFacet(IReadOnlyList<(string? NamespaceUri, string Name)> objectPath);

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
