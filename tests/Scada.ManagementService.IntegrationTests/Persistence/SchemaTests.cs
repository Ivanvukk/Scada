using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Scada.ManagementService.IntegrationTests.Rig;

namespace Scada.ManagementService.IntegrationTests.Persistence;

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

    [Fact]
    [Trait("Requirement", "SDS-CFG-09")]
    [Trait("Requirement", "SDS-CFG-67")]
    [Trait("Requirement", "SDS-CFG-11")]
    public async Task Start_migrates_the_devices_table_with_integer_enums_text_settings_and_timestamptz()
    {
        await using (var service = postgres.StartService())
        {
            _ = service.CreateClient();
        }

        var columns = (await QueryAsync(
                "SELECT column_name, data_type FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'devices'"))
            .ToDictionary(r => r[0], r => r[1]);
        var migrations = await QueryAsync("SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\"");

        Assert.Equal("integer", columns["DeviceType"]);
        Assert.Equal("integer", columns["Authentication"]);
        Assert.Equal("text", columns["Settings"]);
        Assert.Equal("timestamp with time zone", columns["CreatedAt"]);
        Assert.Equal("timestamp with time zone", columns["UpdatedAt"]);
        Assert.Equal("timestamp with time zone", columns["ArchivedAt"]);
        Assert.Contains(migrations, m => m[0].EndsWith("_InitialCreate", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.12")]
    [Trait("Requirement", "FDS-CFG-05.13")]
    [Trait("Requirement", "SDS-CFG-27")]
    public async Task Devices_name_index_is_unique_and_filtered_on_not_archived()
    {
        await using (var service = postgres.StartService())
        {
            _ = service.CreateClient();
        }

        var index = Assert.Single(await QueryAsync(
            "SELECT indexdef FROM pg_indexes WHERE tablename = 'devices' AND indexname = 'IX_devices_Name'"))[0];

        Assert.StartsWith("CREATE UNIQUE INDEX", index, StringComparison.Ordinal);
        Assert.Contains("(\"Name\")", index, StringComparison.Ordinal);
        Assert.Contains("WHERE (\"ArchivedAt\" IS NULL)", index, StringComparison.Ordinal);
        Assert.DoesNotContain("lower(", index, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-06.2")]
    [Trait("Requirement", "FDS-CFG-02.17")]
    [Trait("Requirement", "SDS-CFG-08")]
    [Trait("Requirement", "SDS-CFG-09")]
    [Trait("Requirement", "SDS-CFG-66")]
    public async Task Start_migrates_the_tags_table_with_a_nullable_device_id_and_no_runtime_columns()
    {
        await using (var service = postgres.StartService())
        {
            _ = service.CreateClient();
        }

        var columns = (await QueryAsync(
                "SELECT column_name, data_type, is_nullable FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'tags'"))
            .ToDictionary(r => r[0], r => (Type: r[1], Nullable: r[2]));
        var migrations = await QueryAsync("SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\"");

        Assert.Equal(("uuid", "YES"), columns["DeviceId"]);
        Assert.Equal("integer", columns["TagType"].Type);
        Assert.Equal("integer", columns["DataAccess"].Type);
        Assert.Equal("integer", columns["DataType"].Type);
        Assert.Equal("timestamp with time zone", columns["CreatedAt"].Type);
        Assert.Equal("timestamp with time zone", columns["UpdatedAt"].Type);
        Assert.Equal("timestamp with time zone", columns["ArchivedAt"].Type);
        Assert.DoesNotContain("CurrentValue", columns.Keys);
        Assert.DoesNotContain("PreviousValue", columns.Keys);
        Assert.DoesNotContain("Quality", columns.Keys);
        Assert.DoesNotContain("ValueTimestamp", columns.Keys);
        Assert.DoesNotContain("AlarmEnabled", columns.Keys);
        Assert.DoesNotContain("HighAlarmLimit", columns.Keys);
        Assert.DoesNotContain("LowAlarmLimit", columns.Keys);
        Assert.Contains(migrations, m => m[0].EndsWith("_AddTags", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.9")]
    [Trait("Requirement", "SDS-CFG-31")]
    [Trait("Requirement", "SDS-CFG-66")]
    public async Task Tags_device_id_is_a_restrict_foreign_key_to_devices()
    {
        await using (var service = postgres.StartService())
        {
            _ = service.CreateClient();
        }

        var definition = Assert.Single(await QueryAsync(
            "SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conrelid = 'tags'::regclass AND contype = 'f'"))[0];

        Assert.StartsWith("FOREIGN KEY (\"DeviceId\") REFERENCES devices(\"Id\")", definition, StringComparison.Ordinal);
        Assert.Contains("ON DELETE RESTRICT", definition, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.7")]
    [Trait("Requirement", "SDS-CFG-32")]
    [Trait("Requirement", "SDS-CFG-66")]
    public async Task Tags_name_index_is_unique_and_not_filtered()
    {
        await using (var service = postgres.StartService())
        {
            _ = service.CreateClient();
        }

        var index = Assert.Single(await QueryAsync(
            "SELECT indexdef FROM pg_indexes WHERE tablename = 'tags' AND indexname = 'IX_tags_Name'"))[0];

        Assert.StartsWith("CREATE UNIQUE INDEX", index, StringComparison.Ordinal);
        Assert.Contains("(\"Name\")", index, StringComparison.Ordinal);
        Assert.DoesNotContain("WHERE", index, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-08.1")]
    [Trait("Requirement", "SDS-CFG-33")]
    [Trait("Requirement", "SDS-CFG-66")]
    public async Task Tags_device_id_has_an_index()
    {
        await using (var service = postgres.StartService())
        {
            _ = service.CreateClient();
        }

        var index = Assert.Single(await QueryAsync(
            "SELECT indexdef FROM pg_indexes WHERE tablename = 'tags' AND indexname = 'IX_tags_DeviceId'"))[0];

        Assert.Contains("(\"DeviceId\")", index, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-05.2")]
    [Trait("Requirement", "SDS-JOB-05")]
    public async Task Jobs_planned_day_has_a_non_unique_index()
    {
        await using (var service = postgres.StartService())
        {
            _ = service.CreateClient();
        }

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
        await using (var service = postgres.StartService())
        {
            _ = service.CreateClient();
        }

        var foreignKeys = await QueryAsync("SELECT conname FROM pg_constraint WHERE conrelid = 'jobs'::regclass AND contype = 'f'");

        Assert.Empty(foreignKeys);
    }

    [Fact]
    [Trait("Requirement", "SDS-CFG-02")]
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
