using Npgsql;

namespace Scada.EventService.Endpoints;

/// <summary>
/// Read endpoints of the Event store.
/// </summary>
// SDS-EVT-48 — Maps the latest records endpoint
public static class EventEndpoints
{
    /// <summary>
    /// Path of the latest records endpoint.
    /// </summary>
    public const string LatestPath = "/api/events/latest";

    // SDS-EVT-49, SDS-EVT-50, SDS-EVT-51 — One SELECT, latest 100 by device time then insert order
    private const string LatestSql = """
        SELECT device_id, device_time, severity, event_type_name, message, is_alarm
        FROM events
        ORDER BY device_time DESC, sequence DESC
        LIMIT 100
        """;

    /// <summary>
    /// Maps <c>GET /api/events/latest</c>.
    /// </summary>
    /// <param name="endpoints">Endpoint route builder of the application.</param>
    // SDS-EVT-48 — Map GET /api/events/latest
    public static void MapEventEndpoints(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGet(LatestPath, GetLatestAsync);

    /// <summary>
    /// Reads the latest event records of all devices, latest first.
    /// </summary>
    // SDS-EVT-49, SDS-EVT-53 — Read via registered data source, token passed, exceptions propagate
    private static async Task<List<LatestEvent>> GetLatestAsync(NpgsqlDataSource dataSource, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(LatestSql);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var events = new List<LatestEvent>();
        while (await reader.ReadAsync(ct))
        {
            events.Add(new LatestEvent(
                reader.GetGuid(0),
                reader.GetFieldValue<DateTimeOffset>(1),
                reader.GetInt16(2),
                reader.GetString(3),
                await reader.IsDBNullAsync(4, ct) ? null : reader.GetString(4),
                reader.GetBoolean(5)));
        }

        return events;
    }

    /// <summary>
    /// One event record of the latest records answer, serialized with camelCase names.
    /// </summary>
    // SDS-EVT-52 — The six fields of the answer
    internal sealed record LatestEvent(Guid DeviceId, DateTimeOffset DeviceTime, short Severity, string EventTypeName, string? Message, bool IsAlarm);
}
