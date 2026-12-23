using System.Globalization;
using Npgsql;

namespace Scada.AlarmService.Partitions;

/// <summary>
/// Creates the monthly partitions of table <c>alarm_events</c> ahead of time and drops those older than the retention.
/// A failed pass is logged and rethrown, which stops the host.
/// </summary>
/// <param name="dataSource">Data source of the Alarm store.</param>
/// <param name="timeProvider">Clock of the passes.</param>
/// <param name="logger">Logger of the service.</param>
// SDS-ALM-23 — Background service running the maintenance passes
internal sealed partial class PartitionMaintenanceService(
    NpgsqlDataSource dataSource,
    TimeProvider timeProvider,
    ILogger<PartitionMaintenanceService> logger) : BackgroundService
{
    // SDS-ALM-23 — One pass every 1 hour
    private static readonly TimeSpan Period = TimeSpan.FromHours(1);

    // SDS-ALM-24 — Current and next 2 UTC months
    private const int MonthsPrepared = 3;

    // SDS-ALM-25 — Retention of 1 year
    private const int RetentionYears = 1;

    // SDS-ALM-26 — Partitions from pg_inherits, upper bound from pg_get_expr
    private const string PartitionsSql = """
        SELECT c.relname,
               format('%I.%I', n.nspname, c.relname),
               substring(pg_get_expr(c.relpartbound, c.oid) FROM $re$TO \('([^']*)'\)$re$)::timestamptz
        FROM pg_inherits i
        JOIN pg_class c ON c.oid = i.inhrelid
        JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE i.inhparent = 'alarm_events'::regclass
        """;

    /// <inheritdoc />
    // SDS-ALM-23, SDS-ALM-27 — Pass at start, then hourly, rethrow on failure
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

    // SDS-ALM-24, SDS-ALM-36 — Create current and next 2 months, log created
    private async Task CreatePartitionsAsync(DateTimeOffset now, List<Partition> existing, CancellationToken ct)
    {
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < MonthsPrepared; i++)
        {
            var from = monthStart.AddMonths(i);
            var to = from.AddMonths(1);
            var name = string.Create(CultureInfo.InvariantCulture, $"alarm_events_{from:yyyy_MM}");
            var sql = string.Create(
                CultureInfo.InvariantCulture,
                $"CREATE TABLE IF NOT EXISTS {name} PARTITION OF alarm_events FOR VALUES FROM ('{from:yyyy-MM-dd HH:mm:ss}+00') TO ('{to:yyyy-MM-dd HH:mm:ss}+00')");
            await using var command = dataSource.CreateCommand(sql);
            await command.ExecuteNonQueryAsync(ct);
            // SDS-ALM-37 — Log created only when absent before the pass
            if (!existing.Exists(partition => partition.Name == name))
            {
                Log.PartitionCreated(logger, name);
            }
        }
    }

    // SDS-ALM-25, SDS-ALM-36 — Drop partitions whose upper bound is 1 year old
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

    // SDS-ALM-26 — Read partitions and bounds from the catalog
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
                throw new InvalidOperationException($"Partition {name} of alarm_events has no upper time bound.");
            }

            partitions.Add(new Partition(name, reader.GetString(1), reader.GetFieldValue<DateTimeOffset>(2)));
        }

        return partitions;
    }

    /// <summary>A partition of table <c>alarm_events</c>.</summary>
    /// <param name="Name">Table name.</param>
    /// <param name="QualifiedName">Quoted schema and table name.</param>
    /// <param name="UpperBound">Exclusive upper bound of <c>device_time</c>.</param>
    private sealed record Partition(string Name, string QualifiedName, DateTimeOffset UpperBound);

    /// <summary>Source-generated log methods.</summary>
    private static partial class Log
    {
        // SDS-ALM-36 — Created partition at Information
        [LoggerMessage(Level = LogLevel.Information, Message = "Created partition {Partition} of alarm_events")]
        public static partial void PartitionCreated(ILogger logger, string partition);

        // SDS-ALM-36 — Dropped partition at Information
        [LoggerMessage(Level = LogLevel.Information, Message = "Dropped partition {Partition} of alarm_events")]
        public static partial void PartitionDropped(ILogger logger, string partition);

        // SDS-ALM-38 — Failed pass at Error with the exception
        [LoggerMessage(Level = LogLevel.Error, Message = "Partition maintenance pass failed, stopping the AlarmService")]
        public static partial void PassFailed(ILogger logger, Exception exception);
    }
}
