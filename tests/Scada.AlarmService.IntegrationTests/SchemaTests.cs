using Scada.AlarmService.IntegrationTests.Rig;
using Scada.AlarmService.Schema;

namespace Scada.AlarmService.IntegrationTests;

/// <summary>
/// Tables <c>alarm_events</c>, <c>alarm_state</c>, and <c>alarm_checkpoint</c> as the schema scripts create them.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SchemaTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private static async Task<string[][]> ColumnsAsync(TestDatabase database, string table)
    {
        var columns = await database.QueryAsync($"""
            SELECT column_name, data_type, is_nullable, coalesce(column_default, ''), is_identity, coalesce(identity_generation, '')
            FROM information_schema.columns WHERE table_name = '{table}' AND table_schema = current_schema() ORDER BY ordinal_position
            """);
        return [.. columns.ConvertAll(static row => Array.ConvertAll(row, static value => (string)value!))];
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-01.2")]
    [Trait("Requirement", "FDS-ALM-01.3")]
    [Trait("Requirement", "FDS-ALM-01.5")]
    [Trait("Requirement", "FDS-ALM-01.7")]
    [Trait("Requirement", "FDS-ALM-02.4")]
    [Trait("Requirement", "SDS-ALM-05")]
    [Trait("Requirement", "SDS-ALM-06")]
    [Trait("Requirement", "SDS-ALM-07")]
    [Trait("Requirement", "SDS-ALM-08")]
    [Trait("Requirement", "SDS-ALM-09")]
    [Trait("Requirement", "SDS-ALM-13")]
    [Trait("Requirement", "SDS-ALM-48")]
    public async Task Script_creates_alarm_events_with_the_event_columns_plus_active_and_tx_id_and_runs_twice()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        await new SchemaInitializer(database.DataSource).RunAsync(CancellationToken.None);

        string[][] expected =
        [
            ["sequence", "bigint", "NO", "", "YES", "ALWAYS"],
            ["device_id", "uuid", "NO", "", "NO", ""],
            ["kind", "smallint", "NO", "", "NO", ""],
            ["event_id", "text", "NO", "", "NO", ""],
            ["event_type", "text", "NO", "", "NO", ""],
            ["event_type_name", "text", "NO", "", "NO", ""],
            ["device_time", "timestamp with time zone", "NO", "", "NO", ""],
            ["recorded_time", "timestamp with time zone", "NO", "now()", "NO", ""],
            ["severity", "smallint", "NO", "", "NO", ""],
            ["message", "text", "YES", "", "NO", ""],
            ["source_name", "text", "YES", "", "NO", ""],
            ["condition_id", "text", "NO", "", "NO", ""],
            ["active", "boolean", "NO", "", "NO", ""],
            ["tx_id", "xid8", "NO", "pg_current_xact_id()", "NO", ""],
        ];
        Assert.Equal(expected, await ColumnsAsync(database, "alarm_events"));
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-01.7")]
    [Trait("Requirement", "SDS-ALM-56")]
    public async Task Insert_into_alarm_events_without_condition_id_is_refused()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);

        var exception = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => database.ExecuteAsync($"""
            INSERT INTO alarm_events (device_id, kind, event_id, event_type, event_type_name, device_time, severity, active)
            VALUES ('{Guid.NewGuid()}', 1, 'e1', 'i=2915', 'AlarmConditionType', '{Now:O}', 500, true)
            """));

        Assert.Equal(Npgsql.PostgresErrorCodes.NotNullViolation, exception.SqlState);
        Assert.Equal("condition_id", exception.ColumnName);
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-01.1")]
    [Trait("Requirement", "FDS-ALM-01.2")]
    [Trait("Requirement", "SDS-ALM-06")]
    [Trait("Requirement", "SDS-ALM-12")]
    [Trait("Requirement", "SDS-ALM-48")]
    public async Task Alarm_events_is_range_partitioned_on_device_time_without_a_default_partition()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);

        var rows = await database.QueryAsync("""
            SELECT p.partstrat::text, a.attname::text, p.partdefid::oid::bigint
            FROM pg_partitioned_table p
            JOIN pg_attribute a ON a.attrelid = p.partrelid AND a.attnum = p.partattrs[0]
            WHERE p.partrelid = 'alarm_events'::regclass
            """);

        var row = Assert.Single(rows);
        Assert.Equal("r", row[0]);
        Assert.Equal("device_time", row[1]);
        Assert.Equal(0L, row[2]);
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-01.4")]
    [Trait("Requirement", "FDS-ALM-01.6")]
    [Trait("Requirement", "FDS-ALM-02.4")]
    [Trait("Requirement", "SDS-ALM-10")]
    [Trait("Requirement", "SDS-ALM-11")]
    [Trait("Requirement", "SDS-ALM-14")]
    [Trait("Requirement", "SDS-ALM-48")]
    public async Task Alarm_events_has_the_unique_key_the_projector_index_and_no_foreign_key()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);

        var constraints = await database.QueryAsync("SELECT contype::text, pg_get_constraintdef(oid) FROM pg_constraint WHERE conrelid = 'alarm_events'::regclass");
        var indexes = await database.QueryAsync("SELECT indexdef FROM pg_indexes WHERE tablename = 'alarm_events' AND indexname = 'alarm_events_tx_id_sequence_idx'");

        Assert.Equal<object?[]>([["u", "UNIQUE (device_id, event_id, device_time)"]], constraints);
        Assert.EndsWith("USING btree (tx_id, sequence)", (string)Assert.Single(indexes)[0]!, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-02.1")]
    [Trait("Requirement", "FDS-ALM-02.6")]
    [Trait("Requirement", "FDS-ALM-03.1")]
    [Trait("Requirement", "SDS-ALM-15")]
    [Trait("Requirement", "SDS-ALM-16")]
    [Trait("Requirement", "SDS-ALM-17")]
    [Trait("Requirement", "SDS-ALM-48")]
    public async Task Script_creates_alarm_state_keyed_by_alarm_and_a_one_row_checkpoint_at_zero()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        await database.ExecuteAsync("UPDATE alarm_checkpoint SET tx_id = '5', sequence = 7");
        await new SchemaInitializer(database.DataSource).RunAsync(CancellationToken.None);

        string[][] expected =
        [
            ["device_id", "uuid", "NO", "", "NO", ""],
            ["condition_id", "text", "NO", "", "NO", ""],
            ["active", "boolean", "NO", "", "NO", ""],
            ["severity", "smallint", "NO", "", "NO", ""],
            ["message", "text", "YES", "", "NO", ""],
            ["event_id", "text", "NO", "", "NO", ""],
            ["device_time", "timestamp with time zone", "NO", "", "NO", ""],
            ["tx_id", "xid8", "NO", "", "NO", ""],
            ["sequence", "bigint", "NO", "", "NO", ""],
        ];
        Assert.Equal(expected, await ColumnsAsync(database, "alarm_state"));
        Assert.Equal<object?[]>(
            [["PRIMARY KEY (device_id, condition_id)"]],
            await database.QueryAsync("SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conrelid = 'alarm_state'::regclass"));
        // The second run keeps the checkpoint, so a restart of the service never resets it.
        Assert.Equal(["5", 7L], await database.CheckpointAsync());
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => database.ExecuteAsync("INSERT INTO alarm_checkpoint (id, tx_id, sequence) VALUES (false, '0', 0)"));
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-03.1")]
    [Trait("Requirement", "SDS-ALM-17")]
    [Trait("Requirement", "SDS-ALM-48")]
    public async Task Checkpoint_starts_at_zero()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);

        Assert.Equal<object?[]>([["0", 0L]], await database.QueryAsync("SELECT tx_id::text, sequence FROM alarm_checkpoint"));
    }
}
