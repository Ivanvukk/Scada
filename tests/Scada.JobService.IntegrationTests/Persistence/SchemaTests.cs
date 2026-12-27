using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Scada.JobService.IntegrationTests.Rig;

namespace Scada.JobService.IntegrationTests.Persistence;

/// <summary>
/// Database schema created by the migration at start, and the hosting configuration.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SchemaTests(PostgresFixture postgres)
{
    private async Task<List<string[]>> QueryAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string[]>();
        while (await reader.ReadAsync())
        {
            var row = new string[reader.FieldCount];
            for (var i = 0; i < row.Length; i++)
            {
                row[i] = reader.IsDBNull(i) ? "" : reader.GetValue(i).ToString()!;
            }

            rows.Add(row);
        }

        return rows;
    }

    private async Task StartOnceAsync()
    {
        await using var service = postgres.StartService();
        _ = service.CreateClient();
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-05.5")]
    [Trait("Requirement", "SDS-JOB-04")]
    [Trait("Requirement", "SDS-JOB-08")]
    public async Task Start_migrates_the_jobs_table_with_date_timestamptz_and_integer_send_state()
    {
        await StartOnceAsync();

        var columns = (await QueryAsync(
                "SELECT column_name, data_type FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'jobs'"))
            .ToDictionary(r => r[0], r => r[1]);
        var migrations = await QueryAsync("SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\" ORDER BY \"MigrationId\"");

        Assert.Equal("date", columns["PlannedDay"]);
        Assert.Equal("timestamp with time zone", columns["SentAt"]);
        Assert.Equal("integer", columns["SendState"]);
        Assert.Equal("_InitialCreate", migrations[0][0][^14..]);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-01.13")]
    [Trait("Requirement", "FDS-JOB-05.5")]
    [Trait("Requirement", "SDS-JOB-126")]
    [Trait("Requirement", "SDS-JOB-127")]
    public async Task Start_migrates_the_required_time_column_planned_start_with_00_00_as_default()
    {
        await StartOnceAsync();

        var column = Assert.Single(await QueryAsync(
            "SELECT data_type, is_nullable, column_default FROM information_schema.columns "
            + "WHERE table_schema = 'public' AND table_name = 'jobs' AND column_name = 'planned_start'"));
        var migrations = (await QueryAsync("SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\" ORDER BY \"MigrationId\""))
            .Select(r => r[0]).ToList();

        Assert.Equal("time without time zone", column[0]);
        Assert.Equal("NO", column[1]);
        Assert.StartsWith("'00:00:00'", column[2], StringComparison.Ordinal);
        Assert.Equal(["_InitialCreate", "_AddPlannedStart", "_AddJobQueues"], migrations.Select(m => m[m.IndexOf('_', StringComparison.Ordinal)..]).ToList());
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-05.2")]
    [Trait("Requirement", "SDS-JOB-05")]
    public async Task Jobs_planned_day_has_a_non_unique_index()
    {
        await StartOnceAsync();

        var index = Assert.Single(await QueryAsync(
            "SELECT indexdef FROM pg_indexes WHERE tablename = 'jobs' AND indexname = 'IX_jobs_PlannedDay'"))[0];

        Assert.StartsWith("CREATE INDEX", index, StringComparison.Ordinal);
        Assert.Contains("(\"PlannedDay\")", index, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-02.8")]
    [Trait("Requirement", "SDS-JOB-06")]
    public async Task Jobs_has_no_foreign_key()
    {
        await StartOnceAsync();

        var foreignKeys = await QueryAsync("SELECT conname FROM pg_constraint WHERE conrelid = 'jobs'::regclass AND contype = 'f'");

        Assert.Empty(foreignKeys);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-05.5")]
    [Trait("Requirement", "SDS-JOB-111")]
    public async Task Only_the_https_kestrel_endpoint_is_configured()
    {
        await using var service = postgres.StartService();
        _ = service.CreateClient();
        var endpoints = service.Services.GetRequiredService<IConfiguration>().GetSection("Kestrel:Endpoints").GetChildren().ToList();

        var endpoint = Assert.Single(endpoints);
        Assert.Equal("Https", endpoint.Key);
        Assert.StartsWith("https://", endpoint["Url"], StringComparison.Ordinal);
    }
}
