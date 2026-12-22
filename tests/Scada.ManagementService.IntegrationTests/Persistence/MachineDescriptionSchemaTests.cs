using Npgsql;
using Scada.ManagementService.IntegrationTests.Rig;

namespace Scada.ManagementService.IntegrationTests.Persistence;

/// <summary>
/// The table <c>machine_descriptions</c> created by the migration at start.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class MachineDescriptionSchemaTests(PostgresFixture postgres)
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
    [Trait("Requirement", "FDS-MD-01.7")]
    [Trait("Requirement", "SDS-MD-15")]
    [Trait("Requirement", "SDS-MD-16")]
    [Trait("Requirement", "SDS-MD-17")]
    [Trait("Requirement", "SDS-MD-18")]
    public async Task Start_migrates_machine_descriptions_keyed_by_device_with_jsonb_content_and_a_restricted_foreign_key()
    {
        await using (var service = postgres.StartService())
        {
            _ = service.CreateClient();
        }

        var columns = (await QueryAsync(
                "SELECT column_name, data_type FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'machine_descriptions'"))
            .ToDictionary(r => r[0], r => r[1]);
        var primaryKey = Assert.Single(await QueryAsync(
            "SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conrelid = 'machine_descriptions'::regclass AND contype = 'p'"))[0];
        var foreignKey = Assert.Single(await QueryAsync(
            "SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conrelid = 'machine_descriptions'::regclass AND contype = 'f'"))[0];
        var migrations = await QueryAsync("SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\"");

        Assert.Equal(3, columns.Count);
        Assert.Equal("uuid", columns["DeviceId"]);
        Assert.Equal("timestamp with time zone", columns["ReportTime"]);
        Assert.Equal("jsonb", columns["Content"]);
        Assert.Equal("PRIMARY KEY (\"DeviceId\")", primaryKey);
        Assert.Equal("FOREIGN KEY (\"DeviceId\") REFERENCES devices(\"Id\") ON DELETE RESTRICT", foreignKey);
        Assert.Contains(migrations, m => m[0].EndsWith("_AddMachineDescriptions", StringComparison.Ordinal));
    }
}
