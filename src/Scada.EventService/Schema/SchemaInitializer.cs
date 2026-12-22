using Npgsql;

namespace Scada.EventService.Schema;

/// <summary>
/// Runs the numbered, idempotent SQL scripts embedded in the EventService against the Event store.
/// </summary>
/// <param name="dataSource">Data source of the Event store, connected as the owner of <c>events</c>.</param>
// SDS-EVT-04, SDS-EVT-13 — Schema scripts run as the owner of events
internal sealed class SchemaInitializer(NpgsqlDataSource dataSource)
{
    /// <summary>Resource name prefix of the embedded scripts.</summary>
    private const string ResourcePrefix = "Scada.EventService.Schema.";

    /// <summary>Script that creates table <c>events</c> and role <c>events_writer</c>.</summary>
    // SDS-EVT-05, SDS-EVT-06, SDS-EVT-07, SDS-EVT-08, SDS-EVT-09, SDS-EVT-10, SDS-EVT-11, SDS-EVT-12, SDS-EVT-18 — Events table and role script
    private const string EventsScript = "001-events.sql";

    /// <summary>The scripts in the order they run.</summary>
    private static readonly string[] Scripts = [EventsScript];

    /// <summary>
    /// Runs every script in number order.
    /// </summary>
    /// <param name="ct">Cancels the run.</param>
    // SDS-EVT-04 — Run the embedded scripts in number order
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
