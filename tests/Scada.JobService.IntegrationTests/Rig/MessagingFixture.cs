using System.Security.Cryptography;
using RabbitMQ.Client;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace Scada.JobService.IntegrationTests.Rig;

/// <summary>
/// A PostgreSQL and a RabbitMQ container shared by every test of the <see cref="MessagingCollection"/>.
/// </summary>
public sealed class MessagingFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder(TestImages.Postgres)
        .WithDatabase("scada_jobs")
        .WithUsername("scada-it")
        .WithPassword(NewPassword())
        .Build();

    private readonly RabbitMqContainer _rabbitMq = new RabbitMqBuilder(TestImages.RabbitMq)
        .WithUsername("scada-it")
        .WithPassword(NewPassword())
        .Build();

    /// <summary>Connection string of the test database, with the generated credentials.</summary>
    public string ConnectionString => _postgres.GetConnectionString();

    /// <summary>AMQP URI of the broker, with the generated credentials.</summary>
    public Uri BrokerUri => new(_rabbitMq.GetConnectionString());

    /// <summary>Starts a JobService on the test database and the test broker, with a new empty fake ManagementService.</summary>
    public JobServiceFactory StartService() => new(ConnectionString, new FakeManagementService(), BrokerUri);

    /// <summary>Opens a connection of the test to the broker.</summary>
    public Task<IConnection> ConnectAsync() => new ConnectionFactory { Uri = BrokerUri }.CreateConnectionAsync();

    /// <inheritdoc />
    public Task InitializeAsync() => Task.WhenAll(_postgres.StartAsync(), _rabbitMq.StartAsync());

    /// <inheritdoc />
    public async Task DisposeAsync()
    {
        await _rabbitMq.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    private static string NewPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
}

/// <summary>
/// xUnit collection that shares one <see cref="MessagingFixture"/>.
/// </summary>
[CollectionDefinition(Name)]
public sealed class MessagingCollection : ICollectionFixture<MessagingFixture>
{
    /// <summary>Collection name.</summary>
    public const string Name = "Messaging";
}
