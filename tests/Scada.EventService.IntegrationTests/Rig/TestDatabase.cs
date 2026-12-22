using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Scada.EventService.Partitions;
using Scada.EventService.Schema;
using Scada.EventStore;

namespace Scada.EventService.IntegrationTests.Rig;

/// <summary>
/// A fresh database of the test container, connected as its owner.
/// </summary>
internal sealed class TestDatabase : IAsyncDisposable
{
    private TestDatabase(string connectionString)
    {
        ConnectionString = connectionString;
        DataSource = NpgsqlDataSource.Create(connectionString);
    }

    /// <summary>Connection string of the database, as its owner.</summary>
    public string ConnectionString { get; }

    /// <summary>Data source of the database, as its owner.</summary>
    public NpgsqlDataSource DataSource { get; }

    /// <summary>Creates an empty database.</summary>
    public static async Task<TestDatabase> CreateEmptyAsync(PostgresFixture postgres)
        => new(await postgres.CreateDatabaseAsync());

    /// <summary>Creates a database, runs the schema scripts, and runs one maintenance pass at <paramref name="now"/>.</summary>
    public static async Task<TestDatabase> CreateAsync(PostgresFixture postgres, DateTimeOffset now)
    {
        var database = await CreateEmptyAsync(postgres);
        await new SchemaInitializer(database.DataSource).RunAsync(CancellationToken.None);
        var service = new PartitionMaintenanceService(database.DataSource, new FakeTimeProvider(now), NullLogger<PartitionMaintenanceService>.Instance);
        await service.RunPassAsync(CancellationToken.None);
        return database;
    }

    /// <summary>A writer connected as the owner.</summary>
    public NpgsqlEventStoreWriter Writer() => new(DataSource);

    /// <summary>Runs a statement.</summary>
    public async Task ExecuteAsync(string sql)
    {
        await using var command = DataSource.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Runs a query and returns its rows.</summary>
    public async Task<List<object?[]>> QueryAsync(string sql)
    {
        await using var command = DataSource.CreateCommand(sql);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<object?[]>();
        while (await reader.ReadAsync())
        {
            var row = new object?[reader.FieldCount];
            for (var i = 0; i < row.Length; i++)
            {
                row[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Names of the partitions of <c>events</c>, sorted.</summary>
    public async Task<List<string>> PartitionsAsync()
    {
        var rows = await QueryAsync("SELECT c.relname FROM pg_inherits i JOIN pg_class c ON c.oid = i.inhrelid WHERE i.inhparent = 'events'::regclass ORDER BY 1");
        return rows.ConvertAll(static row => (string)row[0]!);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => DataSource.DisposeAsync();
}
