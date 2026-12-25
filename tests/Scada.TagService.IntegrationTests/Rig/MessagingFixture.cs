using System.Security.Cryptography;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;

namespace Scada.TagService.IntegrationTests.Rig;

/// <summary>
/// A RabbitMQ container shared by every test of the <see cref="MessagingCollection"/>.
/// </summary>
public sealed class MessagingFixture : IAsyncLifetime
{
    private readonly RabbitMqContainer _rabbitMq = new RabbitMqBuilder(TestImages.RabbitMq)
        .WithUsername("scada-it")
        .WithPassword(NewPassword())
        .Build();

    /// <summary>AMQP URI of the broker, with the generated credentials.</summary>
    public Uri BrokerUri => new(_rabbitMq.GetConnectionString());

    /// <summary>Starts a TagService on the test broker, with a new empty fake ManagementService.</summary>
    public TagServiceFactory StartService() => new(BrokerUri, new FakeManagementService());

    /// <summary>Opens a connection of the test to the broker.</summary>
    public Task<IConnection> ConnectAsync() => new ConnectionFactory { Uri = BrokerUri }.CreateConnectionAsync();

    /// <inheritdoc />
    public Task InitializeAsync() => _rabbitMq.StartAsync();

    /// <inheritdoc />
    public Task DisposeAsync() => _rabbitMq.DisposeAsync().AsTask();

    /// <summary>A new random password for a test container.</summary>
    public static string NewPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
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
