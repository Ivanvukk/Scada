using Npgsql;

namespace Scada.AlarmService.Endpoints;

/// <summary>
/// Read endpoints of the Alarm state.
/// </summary>
// SDS-ALM-69 — Maps the latest alarms endpoint
public static class AlarmEndpoints
{
    /// <summary>
    /// Path of the latest alarms endpoint.
    /// </summary>
    public const string LatestPath = "/api/alarms/latest";

    /// <summary>Largest and default number of alarms of one answer.</summary>
    // SDS-ALM-70 — Limit from 1 to 100, 100 by default
    private const int MaxLimit = 100;

    // SDS-ALM-69 — Alarm state of one device, latest change first
    private const string LatestSql = """
        SELECT device_id, condition_id, active, severity, message, device_time
        FROM alarm_state
        WHERE device_id = $1
        ORDER BY device_time DESC, tx_id DESC, sequence DESC
        LIMIT $2
        """;

    /// <summary>
    /// Maps <c>GET /api/alarms/latest</c>.
    /// </summary>
    /// <param name="endpoints">Endpoint route builder of the application.</param>
    // SDS-ALM-69 — Map GET /api/alarms/latest
    public static void MapAlarmEndpoints(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGet(LatestPath, GetLatestAsync);

    /// <summary>
    /// Reads the alarms of a device with the latest changes, latest first.
    /// </summary>
    // SDS-ALM-69, SDS-ALM-70 — Read via registered data source, token passed, exceptions propagate
    private static async Task<IResult> GetLatestAsync(Guid deviceId, int? limit, NpgsqlDataSource dataSource, CancellationToken ct)
    {
        if (limit is < 1 or > MaxLimit)
        {
            return TypedResults.Problem($"The limit must be from 1 to {MaxLimit}.", statusCode: StatusCodes.Status400BadRequest);
        }

        await using var command = dataSource.CreateCommand(LatestSql);
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = deviceId });
        command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = limit ?? MaxLimit });
        await using var reader = await command.ExecuteReaderAsync(ct);
        var alarms = new List<LatestAlarm>();
        while (await reader.ReadAsync(ct))
        {
            alarms.Add(new LatestAlarm(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetBoolean(2),
                reader.GetInt16(3),
                await reader.IsDBNullAsync(4, ct) ? null : reader.GetString(4),
                reader.GetFieldValue<DateTimeOffset>(5)));
        }

        return TypedResults.Ok(alarms);
    }

    /// <summary>
    /// One alarm of the latest alarms answer, serialized with camelCase names.
    /// </summary>
    // SDS-ALM-71 — The six fields of the answer
    internal sealed record LatestAlarm(Guid DeviceId, string ConditionId, bool Active, short Severity, string? Message, DateTimeOffset DeviceTime);
}
