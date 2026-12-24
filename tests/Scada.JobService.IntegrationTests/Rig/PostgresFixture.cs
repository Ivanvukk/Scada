using System.Security.Cryptography;
using Testcontainers.PostgreSql;

namespace Scada.JobService.IntegrationTests.Rig;

/// <summary>
/// One PostgreSQL container shared by every test of the <see cref="PostgresCollection"/>.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder(TestImages.Postgres)
        .WithDatabase("scada_jobs")
        .WithUsername("scada-it")
        .WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)))
        .Build();

    /// <summary>Connection string of the test database, with the generated credentials.</summary>
    public string ConnectionString => _postgres.GetConnectionString();

    /// <summary>Starts a JobService on the test database. Each call is a fresh process-like host, as after a restart.</summary>
    /// <param name="management">Device data to serve, or null for a new empty fake ManagementService.</param>
    public JobServiceFactory StartService(FakeManagementService? management = null) => new(ConnectionString, management ?? new());

    /// <inheritdoc />
    public Task InitializeAsync() => _postgres.StartAsync();

    /// <inheritdoc />
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();
}

/// <summary>
/// xUnit collection that shares one <see cref="PostgresFixture"/>.
/// </summary>
[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    /// <summary>Collection name.</summary>
    public const string Name = "Postgres";
}
