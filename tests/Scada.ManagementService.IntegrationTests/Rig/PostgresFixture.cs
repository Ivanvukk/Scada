using System.Security.Cryptography;
using Testcontainers.PostgreSql;

namespace Scada.ManagementService.IntegrationTests.Rig;

/// <summary>
/// One PostgreSQL container shared by every test of the <see cref="PostgresCollection"/>.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder(TestImages.Postgres)
        .WithDatabase("scada_management")
        .WithUsername("scada-it")
        .WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)))
        .Build();

    /// <summary>Connection string of the test database, with the generated credentials.</summary>
    public string ConnectionString => _postgres.GetConnectionString();

    /// <summary>Starts a ManagementService on the test database. Each call is a fresh process-like host, as after a restart.</summary>
    /// <param name="webRoot">Folder of static files to serve instead of the project's wwwroot, or null for the default.</param>
    public ManagementServiceFactory StartService(string? webRoot = null) => new(ConnectionString, webRoot);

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
