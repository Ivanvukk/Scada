namespace Scada.EventStore;

/// <summary>
/// Whether an event record holds an event reported by a device or an event that a writer raised itself.
/// Stored as <c>smallint</c>. Values are only appended.
/// </summary>
// SDS-EVT-25 — Kind enum stored as smallint
public enum EventKind : short
{
    /// <summary>Event reported by the device.</summary>
    Device = 0,

    /// <summary>System event raised by the device service.</summary>
    System = 1,
}
