using System.Globalization;
using Npgsql;

namespace Scada.EventService.Partitions;

/// <summary>
/// Creates the monthly partitions of table <c>events</c> ahead of time and drops those older than the retention.
/// A failed pass is logged and rethrown, which stops the host.
/// </summary>
/// <param name="dataSource">Data source of the Event store.</param>
/// <param name="timeProvider">Clock of the passes.</param>
/// <param name="logger">Logger of the service.</param>
// SDS-EVT-14 — Background service running the maintenance passes
internal sealed partial class PartitionMaintenanceService(
    NpgsqlDataSource dataSource,
    TimeProvider timeProvider,
    ILogger<PartitionMaintenanceService> logger) : BackgroundService
{
    // SDS-EVT-14 — One pass every 1 hour
    private static readonly TimeSpan Period = TimeSpan.FromHours(1);

    // SDS-EVT-15 — Current and next 2 UTC months
    private const int MonthsPrepared = 3;

    // SDS-EVT-35 — Retention of 1 year
    private const int RetentionYears = 1;

    // SDS-EVT-17 — Partitions from pg_inherits, upper bound from pg_get_expr
    private const string PartitionsSql = """
        SELECT c.relname,
               format('%I.%I', n.nspname, c.relname),
               substring(pg_get_expr(c.relpartbound, c.oid) FROM $re$TO \('([^']*)'\)$re$)::timestamptz
        FROM pg_inherits i
        JOIN pg_class c ON c.oid = i.inhrelid
        JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE i.inhparent = 'events'::regclass
        """;

    /// <inheritdoc />
    // SDS-EVT-14, SDS-EVT-19 — Pass at start, then hourly, rethrow on failure
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await RunPassAsync(stoppingToken);
            using var timer = new PeriodicTimer(Period, timeProvider);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunPassAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is stopping.
        }
        catch (Exception ex)
        {
            Log.PassFailed(logger, ex);
            throw;
        }
    }

    /// <summary>
    /// Runs one maintenance pass at the current time of the clock.
    /// </summary>
    /// <param name="ct">Cancels the pass.</param>
    internal async Task RunPassAsync(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var partitions = await ReadPartitionsAsync(ct);
        await CreatePartitionsAsync(now, partitions, ct);
        await DropPartitionsAsync(now, partitions, ct);
    }

    // SDS-EVT-15, SDS-EVT-20 — Create current and next 2 months, log created
    private async Task CreatePartitionsAsync(DateTimeOffset now, List<Partition> existing, CancellationToken ct)
    {
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < MonthsPrepared; i++)
        {
            var from = monthStart.AddMonths(i);
            var to = from.AddMonths(1);
            var name = string.Create(CultureInfo.InvariantCulture, $"events_{from:yyyy_MM}");
            var sql = string.Create(
                CultureInfo.InvariantCulture,
                $"CREATE TABLE IF NOT EXISTS {name} PARTITION OF events FOR VALUES FROM ('{from:yyyy-MM-dd HH:mm:ss}+00') TO ('{to:yyyy-MM-dd HH:mm:ss}+00')");
            await using var command = dataSource.CreateCommand(sql);
            await command.ExecuteNonQueryAsync(ct);
            // SDS-EVT-42 — Log created only when absent before the pass
            if (!existing.Exists(partition => partition.Name == name))
            {
                Log.PartitionCreated(logger, name);
            }
        }
    }

    // SDS-EVT-35, SDS-EVT-21 — Drop partitions whose upper bound is 1 year old
    private async Task DropPartitionsAsync(DateTimeOffset now, List<Partition> existing, CancellationToken ct)
    {
        var cutoff = now.AddYears(-RetentionYears);
        foreach (var partition in existing)
        {
            if (partition.UpperBound > cutoff)
            {
                continue;
            }

            await using var command = dataSource.CreateCommand($"DROP TABLE {partition.QualifiedName}");
            await command.ExecuteNonQueryAsync(ct);
            Log.PartitionDropped(logger, partition.Name);
        }
    }

    // SDS-EVT-17 — Read partitions and bounds from the catalog
    private async Task<List<Partition>> ReadPartitionsAsync(CancellationToken ct)
    {
        var partitions = new List<Partition>();
        await using var command = dataSource.CreateCommand(PartitionsSql);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var name = reader.GetString(0);
            if (await reader.IsDBNullAsync(2, ct))
            {
                throw new InvalidOperationException($"Partition {name} of events has no upper time bound.");
            }

            partitions.Add(new Partition(name, reader.GetString(1), reader.GetFieldValue<DateTimeOffset>(2)));
        }

        return partitions;
    }

    /// <summary>A partition of table <c>events</c>.</summary>
    /// <param name="Name">Table name.</param>
    /// <param name="QualifiedName">Quoted schema and table name.</param>
    /// <param name="UpperBound">Exclusive upper bound of <c>device_time</c>.</param>
    private sealed record Partition(string Name, string QualifiedName, DateTimeOffset UpperBound);

    /// <summary>Source-generated log methods.</summary>
    private static partial class Log
    {
        // SDS-EVT-20 — Created partition at Information
        [LoggerMessage(Level = LogLevel.Information, Message = "Created partition {Partition} of events")]
        public static partial void PartitionCreated(ILogger logger, string partition);

        // SDS-EVT-21 — Dropped partition at Information
        [LoggerMessage(Level = LogLevel.Information, Message = "Dropped partition {Partition} of events")]
        public static partial void PartitionDropped(ILogger logger, string partition);

        // SDS-EVT-22 — Failed pass at Error with the exception
        [LoggerMessage(Level = LogLevel.Error, Message = "Partition maintenance pass failed, stopping the EventService")]
        public static partial void PassFailed(ILogger logger, Exception exception);
    }
}
