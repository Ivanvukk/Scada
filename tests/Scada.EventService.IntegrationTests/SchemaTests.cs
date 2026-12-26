using Scada.EventService.IntegrationTests.Rig;
using Scada.EventService.Schema;

namespace Scada.EventService.IntegrationTests;

/// <summary>
/// Table <c>events</c> as the schema script creates it.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SchemaTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("Requirement", "FDS-EVT-01.7")]
    [Trait("Requirement", "FDS-EVT-01.3")]
    [Trait("Requirement", "FDS-EVT-01.5")]
    [Trait("Requirement", "SDS-EVT-04")]
    [Trait("Requirement", "SDS-EVT-05")]
    [Trait("Requirement", "SDS-EVT-06")]
    [Trait("Requirement", "SDS-EVT-07")]
    [Trait("Requirement", "SDS-EVT-31")]
    [Trait("Requirement", "SDS-EVT-41")]
    [Trait("Requirement", "SDS-EVT-44")]
    [Trait("Requirement", "FDS-EVT-01.8")]
    [Trait("Requirement", "SDS-EVT-60")]
    public async Task Script_creates_events_with_the_ADR_columns_and_runs_twice()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        await new SchemaInitializer(database.DataSource).RunAsync(CancellationToken.None);

        var columns = await database.QueryAsync("""
            SELECT column_name, data_type, is_nullable, coalesce(column_default, ''), is_identity, coalesce(identity_generation, '')
            FROM information_schema.columns WHERE table_name = 'events' AND table_schema = current_schema() ORDER BY ordinal_position
            """);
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
            ["condition_id", "text", "YES", "", "NO", ""],
            ["is_alarm", "boolean", "NO", "", "NO", ""],
            ["fields", "jsonb", "YES", "", "NO", ""],
        ];
        Assert.Equal(expected, columns.ConvertAll(static row => Array.ConvertAll(row, static value => (string)value!)));
    }

    [Fact]
    [Trait("Requirement", "FDS-EVT-01.1")]
    [Trait("Requirement", "FDS-EVT-01.7")]
    [Trait("Requirement", "SDS-EVT-05")]
    [Trait("Requirement", "SDS-EVT-18")]
    [Trait("Requirement", "SDS-EVT-31")]
    public async Task Events_is_range_partitioned_on_device_time_without_a_default_partition()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);

        var rows = await database.QueryAsync("""
            SELECT p.partstrat::text, a.attname::text, p.partdefid::oid::bigint
            FROM pg_partitioned_table p
            JOIN pg_attribute a ON a.attrelid = p.partrelid AND a.attnum = p.partattrs[0]
            WHERE p.partrelid = 'events'::regclass
            """);

        var row = Assert.Single(rows);
        Assert.Equal("r", row[0]);
        Assert.Equal("device_time", row[1]);
        Assert.Equal(0L, row[2]);
    }

    [Fact]
    [Trait("Requirement", "FDS-EVT-01.7")]
    [Trait("Requirement", "FDS-EVT-01.4")]
    [Trait("Requirement", "FDS-EVT-01.6")]
    [Trait("Requirement", "SDS-EVT-08")]
    [Trait("Requirement", "SDS-EVT-09")]
    [Trait("Requirement", "SDS-EVT-10")]
    [Trait("Requirement", "SDS-EVT-31")]
    public async Task Events_has_the_unique_key_a_severity_check_and_no_foreign_key()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);

        var constraints = await database.QueryAsync("""
            SELECT contype::text, pg_get_constraintdef(oid) FROM pg_constraint WHERE conrelid = 'events'::regclass ORDER BY 1, 2
            """);

        Assert.Equal(2, constraints.Count);
        Assert.Equal("c", constraints[0][0]);
        Assert.Contains("severity >= 1", (string)constraints[0][1]!);
        Assert.Contains("severity <= 1000", (string)constraints[0][1]!);
        Assert.DoesNotContain("kind", (string)constraints[0][1]!);
        Assert.Equal(["u", "UNIQUE (device_id, event_id, device_time)"], constraints[1]);
    }

    // SDS-EVT-58 — Index on device_time DESC, sequence DESC through pg_indexes
    [Fact]
    [Trait("Requirement", "FDS-EVT-04.1")]
    [Trait("Requirement", "FDS-EVT-04.3")]
    [Trait("Requirement", "SDS-EVT-57")]
    [Trait("Requirement", "SDS-EVT-58")]
    public async Task Script_creates_the_latest_records_index_and_runs_twice()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        await new SchemaInitializer(database.DataSource).RunAsync(CancellationToken.None);

        var indexes = await database.QueryAsync("""
            SELECT indexdef FROM pg_indexes
            WHERE tablename = 'events' AND schemaname = current_schema() AND indexdef LIKE '%(device_time DESC, sequence DESC)%'
            """);

        Assert.Single(indexes);
    }

    // SDS-EVT-74 — Indexes for one device and one event type through pg_indexes
    [Theory]
    [InlineData("device_id")]
    [InlineData("event_type_name")]
    [Trait("Requirement", "FDS-EVT-04.4")]
    [Trait("Requirement", "FDS-EVT-04.5")]
    [Trait("Requirement", "SDS-EVT-67")]
    [Trait("Requirement", "SDS-EVT-74")]
    public async Task Script_creates_the_latest_records_index_of_a_filter(string column)
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);

        var indexes = await database.QueryAsync($"""
            SELECT indexdef FROM pg_indexes
            WHERE tablename = 'events' AND schemaname = current_schema() AND indexdef LIKE '%({column}, device_time DESC, sequence DESC)%'
            """);

        Assert.Single(indexes);
    }
}
