using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Scada.AlarmService.IntegrationTests.Rig;
using Scada.AlarmService.Projection;

namespace Scada.AlarmService.IntegrationTests;

/// <summary>
/// <see cref="AlarmProjectionService"/> against a real Alarm store.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class AlarmProjectionServiceTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private static AlarmProjectionService Projector(TestDatabase database, TimeProvider? clock = null, ILogger<AlarmProjectionService>? logger = null)
        => new(database.DataSource, clock ?? new FakeTimeProvider(Now), logger ?? NullLogger<AlarmProjectionService>.Instance);

    /// <summary>Polls until a poll handles no row, and returns the number of rows handled.</summary>
    private static async Task<int> DrainAsync(AlarmProjectionService projector)
    {
        var total = 0;
        int handled;
        while ((handled = await projector.PollAsync(CancellationToken.None)) > 0)
        {
            total += handled;
        }

        return total;
    }

    /// <summary>Inserts one alarm change record on <paramref name="connection"/>, inside its open transaction if any.</summary>
    private static async Task InsertAsync(NpgsqlConnection connection, Guid deviceId, string conditionId, string eventId, bool active)
    {
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO alarm_events (device_id, kind, event_id, event_type, event_type_name, device_time, severity, condition_id, active)
            VALUES ($1, 0, $2, 'nsu=urn:x;i=1', 'AlarmConditionType', $3, 500, $4, $5)
            """,
            connection);
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = deviceId });
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = eventId });
        command.Parameters.Add(new NpgsqlParameter<DateTimeOffset> { TypedValue = Now });
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = conditionId });
        command.Parameters.Add(new NpgsqlParameter<bool> { TypedValue = active });
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-02.1")]
    [Trait("Requirement", "FDS-ALM-02.6")]
    [Trait("Requirement", "FDS-ALM-02.3")]
    [Trait("Requirement", "FDS-ALM-02.4")]
    [Trait("Requirement", "SDS-ALM-29")]
    [Trait("Requirement", "SDS-ALM-31")]
    [Trait("Requirement", "SDS-ALM-51")]
    public async Task Latest_handled_record_decides_the_state_and_an_alarm_without_records_has_none()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceId = Guid.NewGuid();
        var projector = Projector(database);
        var writer = database.Writer();

        await writer.WriteAsync(
            [
                Records.Alarm(deviceId, "cond-x", Now, active: true, eventId: "x1"),
                Records.Alarm(deviceId, "cond-y", Now, active: true, eventId: "y1"),
                Records.Alarm(deviceId, "cond-x", Now.AddSeconds(1), active: false, eventId: "x2"),
            ],
            CancellationToken.None);
        Assert.Equal(3, await DrainAsync(projector));
        Assert.Equal<object?[]>([["cond-x", false, "x2"], ["cond-y", true, "y1"]], await database.StateAsync());

        // A later record with an earlier device time still wins, as it is handled last (default of FDS Q-01).
        await writer.WriteAsync([Records.Alarm(deviceId, "cond-x", Now.AddHours(-1), active: true, eventId: "x3")], CancellationToken.None);
        Assert.Equal(1, await DrainAsync(projector));

        Assert.Equal<object?[]>([["cond-x", true, "x3"], ["cond-y", true, "y1"]], await database.StateAsync());
        Assert.Empty(await database.QueryAsync("SELECT 1 FROM alarm_state WHERE condition_id = 'cond-z'"));
        var state = await database.QueryAsync("""
            SELECT s.severity, s.message, s.device_time, s.tx_id = e.tx_id, s.sequence = e.sequence
            FROM alarm_state s JOIN alarm_events e ON e.event_id = s.event_id WHERE s.condition_id = 'cond-x'
            """);
        Assert.Equal<object?[]>([[(short)700, "Overheat", Now.AddHours(-1).UtcDateTime, true, true]], state);
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-02.4")]
    [Trait("Requirement", "SDS-ALM-13")]
    [Trait("Requirement", "SDS-ALM-29")]
    [Trait("Requirement", "SDS-ALM-31")]
    [Trait("Requirement", "SDS-ALM-51")]
    public async Task Records_are_handled_in_transaction_order_before_sequence_order()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceId = Guid.NewGuid();
        var projector = Projector(database);

        // Transaction A takes its id first but inserts after B, so A has the lower tx_id and the higher sequence.
        await using var early = await database.DataSource.OpenConnectionAsync();
        await using var transactionA = await early.BeginTransactionAsync();
        await using (var takeId = new NpgsqlCommand("SELECT pg_current_xact_id()", early))
        {
            await takeId.ExecuteScalarAsync();
        }

        await database.Writer().WriteAsync([Records.Alarm(deviceId, "cond-x", Now, active: false, eventId: "b")], CancellationToken.None);
        await InsertAsync(early, deviceId, "cond-x", "a", active: true);
        await transactionA.CommitAsync();

        Assert.Equal<object?[]>(
            [["a", "b"]],
            await database.QueryAsync("SELECT (array_agg(event_id ORDER BY tx_id))[1], (array_agg(event_id ORDER BY sequence))[1] FROM alarm_events"));
        Assert.Equal(2, await DrainAsync(projector));
        Assert.Equal<object?[]>([["cond-x", false, "b"]], await database.StateAsync());
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-02.4")]
    [Trait("Requirement", "SDS-ALM-29")]
    [Trait("Requirement", "SDS-ALM-32")]
    [Trait("Requirement", "SDS-ALM-51")]
    public async Task One_poll_handles_at_most_500_records_and_moves_the_checkpoint_with_them()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceId = Guid.NewGuid();
        var records = new List<Scada.EventStore.AlarmRecord>();
        for (var i = 0; i < 501; i++)
        {
            records.Add(Records.Alarm(deviceId, $"cond-{i}", Now));
        }

        await database.Writer().WriteAsync(records, CancellationToken.None);
        var projector = Projector(database);

        Assert.Equal(500, await projector.PollAsync(CancellationToken.None));
        Assert.Equal(500, (await database.StateAsync()).Count);
        Assert.Equal<object?[]>(
            [[true]],
            await database.QueryAsync("SELECT c.sequence = (SELECT sequence FROM alarm_events ORDER BY tx_id, sequence OFFSET 499 LIMIT 1) FROM alarm_checkpoint c"));
        Assert.Equal(1, await projector.PollAsync(CancellationToken.None));
        Assert.Equal(0, await projector.PollAsync(CancellationToken.None));
        Assert.Equal(501, (await database.StateAsync()).Count);
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-02.5")]
    [Trait("Requirement", "FDS-ALM-02.4")]
    [Trait("Requirement", "SDS-ALM-13")]
    [Trait("Requirement", "SDS-ALM-30")]
    [Trait("Requirement", "SDS-ALM-53")]
    public async Task Record_that_becomes_visible_after_later_records_is_handled_exactly_once()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceId = Guid.NewGuid();
        var projector = Projector(database);

        // Transaction A inserts first and stays open while B inserts and commits.
        await using var slow = await database.DataSource.OpenConnectionAsync();
        await using var transactionA = await slow.BeginTransactionAsync();
        await InsertAsync(slow, deviceId, "cond-late", "late", active: true);
        await database.Writer().WriteAsync([Records.Alarm(deviceId, "cond-on-time", Now, eventId: "on-time")], CancellationToken.None);

        Assert.Equal(0, await DrainAsync(projector));
        Assert.Empty(await database.StateAsync());

        await transactionA.CommitAsync();
        Assert.Equal(2, await DrainAsync(projector));
        Assert.Equal<object?[]>([["cond-late", true, "late"], ["cond-on-time", true, "on-time"]], await database.StateAsync());

        // A repeat of the late record would overwrite the marker.
        await database.ExecuteAsync("UPDATE alarm_state SET message = 'marker' WHERE condition_id = 'cond-late'");
        await database.Writer().WriteAsync([Records.Alarm(deviceId, "cond-next", Now, eventId: "next")], CancellationToken.None);
        Assert.Equal(1, await DrainAsync(projector));
        Assert.Equal<object?[]>([["marker"]], await database.QueryAsync("SELECT message FROM alarm_state WHERE condition_id = 'cond-late'"));
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-03.1")]
    [Trait("Requirement", "FDS-ALM-03.2")]
    [Trait("Requirement", "FDS-ALM-03.3")]
    [Trait("Requirement", "SDS-ALM-28")]
    [Trait("Requirement", "SDS-ALM-32")]
    [Trait("Requirement", "SDS-ALM-33")]
    [Trait("Requirement", "SDS-ALM-52")]
    public async Task Restart_continues_after_the_checkpoint_without_loss_or_repeat()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceId = Guid.NewGuid();
        var writer = database.Writer();
        var clock = new FakeTimeProvider(Now);

        using (var first = Projector(database, clock))
        {
            await first.StartAsync(CancellationToken.None);
            await writer.WriteAsync(
                [Records.Alarm(deviceId, "cond-x", Now, eventId: "x1"), Records.Alarm(deviceId, "cond-y", Now, eventId: "y1")],
                CancellationToken.None);
            await Eventually.HoldsAsync(
                async () =>
                {
                    // Each check moves the clock one poll period on, so the 1000 ms timer fires.
                    clock.Advance(TimeSpan.FromMilliseconds(1000));
                    return (await database.StateAsync()).Count == 2;
                },
                () => "the state of both records after a timed poll");
            await first.StopAsync(CancellationToken.None);
        }

        // A repeat of x1 after the restart would overwrite the marker.
        await database.ExecuteAsync("UPDATE alarm_state SET message = 'marker' WHERE condition_id = 'cond-x'");
        await writer.WriteAsync(
            [Records.Alarm(deviceId, "cond-y", Now, active: false, eventId: "y2"), Records.Alarm(deviceId, "cond-z", Now, eventId: "z1")],
            CancellationToken.None);

        using (var second = Projector(database, clock))
        {
            await second.StartAsync(CancellationToken.None);
            await Eventually.HoldsAsync(
                async () => (await database.StateAsync()).Count == 3,
                () => "the state of the records written while stopped, from the poll at start");
            await second.StopAsync(CancellationToken.None);
        }

        Assert.Equal<object?[]>([["cond-x", true, "x1"], ["cond-y", false, "y2"], ["cond-z", true, "z1"]], await database.StateAsync());
        Assert.Equal<object?[]>([["marker"]], await database.QueryAsync("SELECT message FROM alarm_state WHERE condition_id = 'cond-x'"));
        Assert.Equal<object?[]>(
            [[true]],
            await database.QueryAsync("SELECT (c.tx_id, c.sequence) = (SELECT tx_id, sequence FROM alarm_events ORDER BY tx_id DESC, sequence DESC LIMIT 1) FROM alarm_checkpoint c"));
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-03.4")]
    [Trait("Requirement", "SDS-ALM-34")]
    [Trait("Requirement", "SDS-ALM-39")]
    [Trait("Requirement", "SDS-ALM-54")]
    public async Task Rebuild_derives_the_state_of_every_alarm_from_all_kept_records()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceId = Guid.NewGuid();
        var otherDevice = Guid.NewGuid();
        var logger = new ListLogger<AlarmProjectionService>();
        var projector = Projector(database, logger: logger);
        await database.Writer().WriteAsync(
            [
                Records.Alarm(deviceId, "cond-x", Now, eventId: "x1"),
                Records.Alarm(deviceId, "cond-y", Now, eventId: "y1"),
                Records.Alarm(otherDevice, "cond-x", Now, eventId: "ox1"),
                Records.Alarm(deviceId, "cond-x", Now, active: false, eventId: "x2"),
            ],
            CancellationToken.None);
        await DrainAsync(projector);
        await database.ExecuteAsync("DELETE FROM alarm_state WHERE condition_id = 'cond-y'");
        await database.ExecuteAsync("UPDATE alarm_state SET active = true, message = 'wrong' WHERE event_id = 'x2'");
        await database.ExecuteAsync($"INSERT INTO alarm_state VALUES ('{Guid.NewGuid()}', 'cond-q', true, 1, null, 'q', now(), '1', 1)");

        await projector.RebuildAsync(CancellationToken.None);
        Assert.Equal<object?[]>([["0", 0L]], await database.QueryAsync("SELECT tx_id::text, sequence FROM alarm_checkpoint"));
        Assert.Equal(4, await DrainAsync(projector));

        var derived = await database.QueryAsync("""
            SELECT DISTINCT ON (device_id, condition_id) device_id, condition_id, active, severity, message, event_id, device_time, tx_id::text, sequence
            FROM alarm_events ORDER BY device_id, condition_id, tx_id DESC, sequence DESC
            """);
        var state = await database.QueryAsync("""
            SELECT device_id, condition_id, active, severity, message, event_id, device_time, tx_id::text, sequence
            FROM alarm_state ORDER BY device_id, condition_id
            """);
        Assert.Equal(3, state.Count);
        Assert.Equal(derived, state);
        Assert.Single(logger.Entries, static entry => entry.Level == LogLevel.Information && entry.Message.Contains("rebuild", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-02.4")]
    [Trait("Requirement", "SDS-ALM-35")]
    [Trait("Requirement", "SDS-ALM-38")]
    public async Task Failed_poll_is_logged_at_Error_and_stops_the_host()
    {
        await using var database = await TestDatabase.CreateEmptyAsync(postgres);
        var logger = new ListLogger<AlarmProjectionService>();
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton(database.DataSource);
        builder.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        builder.Services.AddSingleton<ILogger<AlarmProjectionService>>(logger);
        builder.Services.AddHostedService<AlarmProjectionService>();
        using var host = builder.Build();
        var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();

        await host.StartAsync();
        await Eventually.HoldsAsync(
            () => Task.FromResult(lifetime.ApplicationStopping.IsCancellationRequested),
            () => "host stopping after a failed poll");

        var entry = Assert.Single(logger.Entries, static entry => entry.Level == LogLevel.Error);
        var error = Assert.IsType<PostgresException>(entry.Exception);
        Assert.Equal(PostgresErrorCodes.UndefinedTable, error.SqlState);
    }
}
