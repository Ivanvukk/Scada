using System.Security.Cryptography;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Scada.EventService.IntegrationTests.Rig;

/// <summary>
/// One PostgreSQL container shared by every test of the <see cref="PostgresCollection"/>. Each test gets its own database.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder(TestImages.Postgres)
        .WithDatabase("scada_events")
        .WithUsername("scada-it")
        .WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)))
        .Build();

    /// <summary>Connection string of the container's first database, as the owner of every test database.</summary>
    public string ConnectionString => _postgres.GetConnectionString();

    /// <summary>Creates an empty database and returns a connection string to it, as its owner.</summary>
    public async Task<string> CreateDatabaseAsync()
    {
        var name = $"evt_{Guid.NewGuid():N}";
        await using var dataSource = NpgsqlDataSource.Create(ConnectionString);
        await using var command = dataSource.CreateCommand($"CREATE DATABASE {name}");
        await command.ExecuteNonQueryAsync();
        return new NpgsqlConnectionStringBuilder(ConnectionString) { Database = name }.ConnectionString;
    }

    /// <summary>Creates a login role that is a member of <c>events_writer</c> and returns a connection string for it.</summary>
    /// <param name="databaseConnectionString">Connection string of the test database.</param>
    public async Task<string> CreateWriterLoginAsync(string databaseConnectionString)
    {
        var user = $"writer_{Guid.NewGuid():N}";
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        await using var dataSource = NpgsqlDataSource.Create(ConnectionString);
        await using var command = dataSource.CreateCommand($"CREATE ROLE {user} LOGIN PASSWORD '{password}' IN ROLE events_writer");
        await command.ExecuteNonQueryAsync();
        return new NpgsqlConnectionStringBuilder(databaseConnectionString) { Username = user, Password = password }.ConnectionString;
    }

    /// <inheritdoc />
    public Task InitializeAsync() => _postgres.StartAsync();

    /// <inheritdoc />
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();
}

/// <summary>
/// xUnit collection that shares one <see cref="PostgresFixture"/>. Its tests run one after the other.
/// </summary>
[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    /// <summary>Collection name.</summary>
    public const string Name = "Postgres";
}
