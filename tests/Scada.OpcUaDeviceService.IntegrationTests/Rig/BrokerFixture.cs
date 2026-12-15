using Testcontainers.RabbitMq;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// A RabbitMQ container alone, for tier 1 tests of the broker adapters. Shared by every test of the <see cref="BrokerCollection"/>.
/// </summary>
public sealed class BrokerFixture : IAsyncLifetime
{
    private readonly RabbitMqContainer _rabbitMq = new RabbitMqBuilder(TestImages.RabbitMq)
        .WithUsername("scada-it")
        .WithPassword(TestSecrets.NewPassword())
        .Build();

    /// <summary>AMQP URI of the broker, with the generated credentials.</summary>
    public Uri BrokerUri => new(_rabbitMq.GetConnectionString());

    /// <inheritdoc />
    public Task InitializeAsync() => _rabbitMq.StartAsync();

    /// <inheritdoc />
    public Task DisposeAsync() => _rabbitMq.DisposeAsync().AsTask();
}

/// <summary>
/// xUnit collection that shares one <see cref="BrokerFixture"/>.
/// </summary>
[CollectionDefinition(Name)]
public sealed class BrokerCollection : ICollectionFixture<BrokerFixture>
{
    /// <summary>Collection name.</summary>
    public const string Name = "Broker";
}
