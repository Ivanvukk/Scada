using Npgsql;

namespace Scada.AlarmService.Schema;

/// <summary>
/// Runs the numbered, idempotent SQL scripts embedded in the AlarmService against the Alarm store.
/// </summary>
/// <param name="dataSource">Data source of the Alarm store, connected as the owner of the tables.</param>
// SDS-ALM-05, SDS-ALM-20 — Schema scripts run as the owner of the tables
internal sealed class SchemaInitializer(NpgsqlDataSource dataSource)
{
    /// <summary>Resource name prefix of the embedded scripts.</summary>
    private const string ResourcePrefix = "Scada.AlarmService.Schema.";

    /// <summary>Script that creates table <c>alarm_events</c> and role <c>alarms_writer</c>.</summary>
    // SDS-ALM-06, SDS-ALM-07, SDS-ALM-08, SDS-ALM-09, SDS-ALM-10, SDS-ALM-11, SDS-ALM-12, SDS-ALM-13, SDS-ALM-14, SDS-ALM-18, SDS-ALM-19 — Alarm events and role script
    private const string AlarmEventsScript = "001-alarm-events.sql";

    /// <summary>Script that creates tables <c>alarm_state</c> and <c>alarm_checkpoint</c>.</summary>
    // SDS-ALM-15, SDS-ALM-16, SDS-ALM-17 — Alarm state and checkpoint script
    private const string AlarmStateScript = "002-alarm-state.sql";

    /// <summary>The scripts in the order they run.</summary>
    private static readonly string[] Scripts = [AlarmEventsScript, AlarmStateScript];

    /// <summary>
    /// Runs every script in number order.
    /// </summary>
    /// <param name="ct">Cancels the run.</param>
    // SDS-ALM-05 — Run the embedded scripts in number order
    public async Task RunAsync(CancellationToken ct)
    {
        foreach (var script in Scripts)
        {
            await using var command = dataSource.CreateCommand(await ReadScriptAsync(script, ct));
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task<string> ReadScriptAsync(string script, CancellationToken ct)
    {
        await using var stream = typeof(SchemaInitializer).Assembly.GetManifestResourceStream(ResourcePrefix + script)
            ?? throw new InvalidOperationException($"Embedded schema script {script} not found.");
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(ct);
    }
}
