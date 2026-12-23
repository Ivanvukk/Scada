using Npgsql;

namespace Scada.EventStore;

/// <summary>
/// Writes event records into table <c>events</c> with one statement per batch.
/// Every database exception reaches the caller. There is no retry and no queue.
/// </summary>
/// <param name="dataSource">Data source of the event store.</param>
// SDS-EVT-29, SDS-EVT-30 — Writer on NpgsqlDataSource, no retry or queue
public sealed class NpgsqlEventStoreWriter(NpgsqlDataSource dataSource) : IEventStoreWriter
{
    // SDS-EVT-27, SDS-EVT-28, SDS-EVT-46 — One unnest insert in list order, ON CONFLICT DO NOTHING
    private const string InsertSql = """
        INSERT INTO events (device_id, kind, event_id, event_type, event_type_name, device_time, severity, message, source_name, condition_id, is_alarm)
        SELECT device_id, kind, event_id, event_type, event_type_name, device_time, severity, message, source_name, condition_id, is_alarm
        FROM unnest($1::uuid[], $2::smallint[], $3::text[], $4::text[], $5::text[], $6::timestamptz[], $7::smallint[], $8::text[], $9::text[], $10::text[], $11::boolean[])
            WITH ORDINALITY AS r(device_id, kind, event_id, event_type, event_type_name, device_time, severity, message, source_name, condition_id, is_alarm, ordinality)
        ORDER BY ordinality
        ON CONFLICT DO NOTHING
        """;

    /// <inheritdoc />
    // SDS-EVT-27, SDS-EVT-30 — Batch insert, token passed to Npgsql
    public async Task WriteAsync(IReadOnlyList<EventRecord> records, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(records);

        var count = records.Count;
        var deviceIds = new Guid[count];
        var kinds = new short[count];
        var eventIds = new string[count];
        var eventTypes = new string[count];
        var eventTypeNames = new string[count];
        var deviceTimes = new DateTimeOffset[count];
        var severities = new short[count];
        var messages = new string?[count];
        var sourceNames = new string?[count];
        var conditionIds = new string?[count];
        var isAlarms = new bool[count];
        for (var i = 0; i < count; i++)
        {
            var record = records[i];
            // SDS-EVT-43 — Reject a non-UTC device time before the database call
            if (record.DeviceTime.Offset != TimeSpan.Zero)
            {
                throw new ArgumentException($"Record {i} has DeviceTime offset {record.DeviceTime.Offset}, only UTC is accepted.", nameof(records));
            }

            deviceIds[i] = record.DeviceId;
            kinds[i] = (short)record.Kind;
            eventIds[i] = record.EventId;
            eventTypes[i] = record.EventType;
            eventTypeNames[i] = record.EventTypeName;
            deviceTimes[i] = record.DeviceTime;
            severities[i] = record.Severity;
            messages[i] = record.Message;
            sourceNames[i] = record.SourceName;
            conditionIds[i] = record.ConditionId;
            isAlarms[i] = record.IsAlarm;
        }

        await using var command = dataSource.CreateCommand(InsertSql);
        command.Parameters.Add(new NpgsqlParameter<Guid[]> { TypedValue = deviceIds });
        command.Parameters.Add(new NpgsqlParameter<short[]> { TypedValue = kinds });
        command.Parameters.Add(new NpgsqlParameter<string[]> { TypedValue = eventIds });
        command.Parameters.Add(new NpgsqlParameter<string[]> { TypedValue = eventTypes });
        command.Parameters.Add(new NpgsqlParameter<string[]> { TypedValue = eventTypeNames });
        command.Parameters.Add(new NpgsqlParameter<DateTimeOffset[]> { TypedValue = deviceTimes });
        command.Parameters.Add(new NpgsqlParameter<short[]> { TypedValue = severities });
        command.Parameters.Add(new NpgsqlParameter<string?[]> { TypedValue = messages });
        command.Parameters.Add(new NpgsqlParameter<string?[]> { TypedValue = sourceNames });
        command.Parameters.Add(new NpgsqlParameter<string?[]> { TypedValue = conditionIds });
        // SDS-EVT-46 — Alarm flag as boolean array
        command.Parameters.Add(new NpgsqlParameter<bool[]> { TypedValue = isAlarms });
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
