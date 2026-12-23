using Npgsql;
using NpgsqlTypes;

namespace Scada.AlarmService.Projection;

/// <summary>
/// Projects the rows of table <c>alarm_events</c> into table <c>alarm_state</c> in Store order <c>(tx_id, sequence)</c>.
/// A failed poll is logged and rethrown, which stops the host.
/// </summary>
/// <param name="dataSource">Data source of the Alarm store.</param>
/// <param name="timeProvider">Clock of the polls.</param>
/// <param name="logger">Logger of the service.</param>
// SDS-ALM-28 — Background service running the projector polls
internal sealed partial class AlarmProjectionService(
    NpgsqlDataSource dataSource,
    TimeProvider timeProvider,
    ILogger<AlarmProjectionService> logger) : BackgroundService
{
    // SDS-ALM-28 — One poll every 1000 ms
    private static readonly TimeSpan Period = TimeSpan.FromMilliseconds(1000);

    // SDS-ALM-29 — At most 500 rows per poll
    internal const int BatchSize = 500;

    // SDS-ALM-33 — Read the checkpoint, locked against a concurrent rebuild
    private const string ReadCheckpointSql = "SELECT tx_id, sequence FROM alarm_checkpoint FOR UPDATE";

    // SDS-ALM-29, SDS-ALM-30 — Rows after the checkpoint whose transactions have all finished
    private const string ReadRowsSql = """
        SELECT device_id, condition_id, active, severity, message, event_id, device_time, tx_id, sequence
        FROM alarm_events
        WHERE (tx_id, sequence) > ($1, $2)
          AND tx_id < pg_snapshot_xmin(pg_current_snapshot())
        ORDER BY tx_id, sequence
        LIMIT $3
        """;

    // SDS-ALM-31 — Latest handled record wins
    private const string UpsertSql = """
        INSERT INTO alarm_state (device_id, condition_id, active, severity, message, event_id, device_time, tx_id, sequence)
        VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9)
        ON CONFLICT (device_id, condition_id) DO UPDATE SET
            active = EXCLUDED.active,
            severity = EXCLUDED.severity,
            message = EXCLUDED.message,
            event_id = EXCLUDED.event_id,
            device_time = EXCLUDED.device_time,
            tx_id = EXCLUDED.tx_id,
            sequence = EXCLUDED.sequence
        """;

    private const string WriteCheckpointSql = "UPDATE alarm_checkpoint SET tx_id = $1, sequence = $2";

    /// <inheritdoc />
    // SDS-ALM-28, SDS-ALM-35 — Poll at start, then every 1000 ms, rethrow on failure
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await PollAsync(stoppingToken);
            using var timer = new PeriodicTimer(Period, timeProvider);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await PollAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is stopping.
        }
        catch (Exception ex)
        {
            Log.PollFailed(logger, ex);
            throw;
        }
    }

    /// <summary>
    /// Handles the next rows after the checkpoint and moves the checkpoint on, in one transaction.
    /// </summary>
    /// <param name="ct">Cancels the poll.</param>
    /// <returns>The number of rows handled.</returns>
    // SDS-ALM-32 — Upserts and checkpoint in one transaction
    internal async Task<int> PollAsync(CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var (txId, sequence) = await ReadCheckpointAsync(connection, ct);
        var rows = await ReadRowsAsync(connection, txId, sequence, ct);
        foreach (var row in rows)
        {
            await UpsertAsync(connection, row, ct);
        }

        if (rows.Count > 0)
        {
            var last = rows[^1];
            await using var command = new NpgsqlCommand(WriteCheckpointSql, connection);
            command.Parameters.Add(Xid8(last.TxId));
            command.Parameters.Add(new NpgsqlParameter<long> { TypedValue = last.Sequence });
            await command.ExecuteNonQueryAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return rows.Count;
    }

    /// <summary>
    /// Empties <c>alarm_state</c> and resets the checkpoint to <c>(0, 0)</c> in one transaction, so that the next polls replay all rows.
    /// </summary>
    /// <param name="ct">Cancels the rebuild.</param>
    // SDS-ALM-34 — Truncate state and reset checkpoint in one transaction
    internal async Task RebuildAsync(CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        // The checkpoint row is locked first, in the same order as a poll, so the two never deadlock.
        await using (var reset = new NpgsqlCommand("UPDATE alarm_checkpoint SET tx_id = '0', sequence = 0", connection))
        {
            await reset.ExecuteNonQueryAsync(ct);
        }

        await using (var truncate = new NpgsqlCommand("TRUNCATE alarm_state", connection))
        {
            await truncate.ExecuteNonQueryAsync(ct);
        }

        await transaction.CommitAsync(ct);
        Log.Rebuilt(logger);
    }

    private static async Task<(ulong TxId, long Sequence)> ReadCheckpointAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(ReadCheckpointSql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            throw new InvalidOperationException("Table alarm_checkpoint has no row.");
        }

        return (reader.GetFieldValue<ulong>(0), reader.GetInt64(1));
    }

    private static async Task<List<AlarmRow>> ReadRowsAsync(NpgsqlConnection connection, ulong txId, long sequence, CancellationToken ct)
    {
        var rows = new List<AlarmRow>();
        await using var command = new NpgsqlCommand(ReadRowsSql, connection);
        command.Parameters.Add(Xid8(txId));
        command.Parameters.Add(new NpgsqlParameter<long> { TypedValue = sequence });
        command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = BatchSize });
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new AlarmRow(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetBoolean(2),
                reader.GetInt16(3),
                await reader.IsDBNullAsync(4, ct) ? null : reader.GetString(4),
                reader.GetString(5),
                reader.GetFieldValue<DateTimeOffset>(6),
                reader.GetFieldValue<ulong>(7),
                reader.GetInt64(8)));
        }

        return rows;
    }

    // SDS-ALM-31 — Upsert the alarm_state row of one handled record
    private static async Task UpsertAsync(NpgsqlConnection connection, AlarmRow row, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(UpsertSql, connection);
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = row.DeviceId });
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = row.ConditionId });
        command.Parameters.Add(new NpgsqlParameter<bool> { TypedValue = row.Active });
        command.Parameters.Add(new NpgsqlParameter<short> { TypedValue = row.Severity });
        command.Parameters.Add(new NpgsqlParameter { Value = (object?)row.Message ?? DBNull.Value, NpgsqlDbType = NpgsqlDbType.Text });
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = row.EventId });
        command.Parameters.Add(new NpgsqlParameter<DateTimeOffset> { TypedValue = row.DeviceTime });
        command.Parameters.Add(Xid8(row.TxId));
        command.Parameters.Add(new NpgsqlParameter<long> { TypedValue = row.Sequence });
        await command.ExecuteNonQueryAsync(ct);
    }

    private static NpgsqlParameter<ulong> Xid8(ulong value) => new() { TypedValue = value, NpgsqlDbType = NpgsqlDbType.Xid8 };

    /// <summary>One row of <c>alarm_events</c> as the projector needs it.</summary>
    private sealed record AlarmRow(
        Guid DeviceId,
        string ConditionId,
        bool Active,
        short Severity,
        string? Message,
        string EventId,
        DateTimeOffset DeviceTime,
        ulong TxId,
        long Sequence);

    /// <summary>Source-generated log methods.</summary>
    private static partial class Log
    {
        // SDS-ALM-39 — Rebuild at Information
        [LoggerMessage(Level = LogLevel.Information, Message = "Alarm state rebuild requested, all alarm change records will be handled again")]
        public static partial void Rebuilt(ILogger logger);

        // SDS-ALM-38 — Failed poll at Error with the exception
        [LoggerMessage(Level = LogLevel.Error, Message = "Alarm projection poll failed, stopping the AlarmService")]
        public static partial void PollFailed(ILogger logger, Exception exception);
    }
}
