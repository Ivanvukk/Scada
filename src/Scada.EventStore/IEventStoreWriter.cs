namespace Scada.EventStore;

/// <summary>
/// Writes event records into the event store.
/// </summary>
// SDS-EVT-23, SDS-EVT-26 — Writer contract in the shared library
public interface IEventStoreWriter
{
    /// <summary>
    /// Inserts <paramref name="records"/> as one transaction, in list order. A record already kept is skipped.
    /// </summary>
    /// <param name="records">Records to insert.</param>
    /// <param name="ct">Cancels the insert.</param>
    Task WriteAsync(IReadOnlyList<EventRecord> records, CancellationToken ct);
}
