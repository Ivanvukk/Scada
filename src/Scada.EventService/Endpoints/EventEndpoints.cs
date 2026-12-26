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

    /// <summary>Largest and default number of records of one answer.</summary>
    // SDS-EVT-68 — Limit from 1 to 100, 100 by default
    private const int MaxLimit = 100;

    /// <summary>
    /// Maps <c>GET /api/events/latest</c>.
    /// </summary>
    /// <param name="endpoints">Endpoint route builder of the application.</param>
    // SDS-EVT-48 — Map GET /api/events/latest
    public static void MapEventEndpoints(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGet(LatestPath, GetLatestAsync);

    /// <summary>
    /// Reads the latest event records, latest first, of all devices or of one device, and of all event types or of one.
    /// </summary>
    // SDS-EVT-53, SDS-EVT-66, SDS-EVT-68 — Read via registered data source, token passed, exceptions propagate
    private static async Task<IResult> GetLatestAsync(
        Guid? deviceId, string? eventTypeName, int? limit, NpgsqlDataSource dataSource, CancellationToken ct)
    {
        if (limit is < 1 or > MaxLimit)
        {
            return TypedResults.Problem($"The limit must be from 1 to {MaxLimit}.", statusCode: StatusCodes.Status400BadRequest);
        }

        await using var command = CreateCommand(dataSource, deviceId, eventTypeName, limit ?? MaxLimit);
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
                reader.GetBoolean(5),
                reader.GetString(6)));
        }

        return TypedResults.Ok(events);
    }

    // SDS-EVT-50, SDS-EVT-51, SDS-EVT-66 — One SELECT with only the given filters, latest first
    private static NpgsqlCommand CreateCommand(NpgsqlDataSource dataSource, Guid? deviceId, string? eventTypeName, int limit)
    {
        var command = dataSource.CreateCommand();
        var filters = new List<string>();
        if (deviceId is { } id)
        {
            command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id });
            filters.Add($"device_id = ${command.Parameters.Count}");
        }

        if (eventTypeName is not null)
        {
            command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = eventTypeName });
            filters.Add($"event_type_name = ${command.Parameters.Count}");
        }

        command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = limit });
        var where = filters.Count == 0 ? string.Empty : "WHERE " + string.Join(" AND ", filters);
        command.CommandText = $"""
            SELECT device_id, device_time, severity, event_type_name, message, is_alarm, event_id
            FROM events
            {where}
            ORDER BY device_time DESC, sequence DESC
            LIMIT ${command.Parameters.Count}
            """;
        return command;
    }

    /// <summary>
    /// One event record of the latest records answer, serialized with camelCase names.
    /// </summary>
    // SDS-EVT-69 — The seven fields of the answer
    internal sealed record LatestEvent(Guid DeviceId, DateTimeOffset DeviceTime, short Severity, string EventTypeName, string? Message, bool IsAlarm, string EventId);
}
