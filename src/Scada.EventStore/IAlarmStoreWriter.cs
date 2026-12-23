namespace Scada.EventStore;

/// <summary>
/// Writes alarm change records into the alarm store.
/// </summary>
// SDS-ALM-40, SDS-ALM-43 — Alarm writer contract in the shared library
public interface IAlarmStoreWriter
{
    /// <summary>
    /// Inserts <paramref name="records"/> as one transaction, in list order. A record already kept is skipped.
    /// </summary>
    /// <param name="records">Records to insert.</param>
    /// <param name="ct">Cancels the insert.</param>
    Task WriteAsync(IReadOnlyList<AlarmRecord> records, CancellationToken ct);
}
