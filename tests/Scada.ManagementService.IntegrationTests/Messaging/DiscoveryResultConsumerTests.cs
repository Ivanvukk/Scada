using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scada.ManagementService.IntegrationTests.Rig;
using Scada.ManagementService.Messaging;
using Scada.ManagementService.Persistence;
using Scada.Messaging;

namespace Scada.ManagementService.IntegrationTests.Messaging;

/// <summary>
/// Handling of one received discovery result message against the real database, without a broker.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class DiscoveryResultConsumerTests(PostgresFixture postgres)
{
    private static readonly DateTime FirstReport = new(2026, 12, 22, 9, 30, 0, 125, DateTimeKind.Utc);
    private static readonly DateTime SecondReport = new(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);

    private ServiceProvider Services(params IInterceptor[] interceptors) => new ServiceCollection()
        .AddDbContext<ManagementDbContext>(o => o.UseNpgsql(postgres.ConnectionString).AddInterceptors(interceptors))
        .BuildServiceProvider();

    private static DiscoveryResultConsumer Consumer(IServiceProvider services, ILogger<DiscoveryResultConsumer> logger) =>
        new(Options.Create(new RabbitMqOptions()), services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, logger);

    /// <summary>Starts the service, which migrates the database, and returns a client of its configuration interface.</summary>
    private (ManagementServiceFactory Service, HttpClient Client) Start()
    {
        var service = postgres.StartService();
        return (service, service.CreateClient());
    }

    private static async Task<MachineDescription?> StoredAsync(IServiceProvider services, Guid deviceId)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();
        return await db.MachineDescriptions.AsNoTracking().FirstOrDefaultAsync(m => m.DeviceId == deviceId);
    }

    [Fact]
    [Trait("Requirement", "FDS-MD-01.1")]
    [Trait("Requirement", "FDS-MD-01.2")]
    [Trait("Requirement", "FDS-MD-01.3")]
    [Trait("Requirement", "SDS-MD-06")]
    [Trait("Requirement", "SDS-MD-10")]
    [Trait("Requirement", "SDS-MD-13")]
    [Trait("Requirement", "SDS-MD-14")]
    [Trait("Requirement", "SDS-MD-15")]
    public async Task A_message_is_stored_with_its_report_time_and_a_later_one_replaces_it()
    {
        var (service, client) = Start();
        await using var _ = service;
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        await using var services = Services();
        var logger = new ListLogger<DiscoveryResultConsumer>();
        var consumer = Consumer(services, logger);
        var first = MachineDescriptionApi.NewResult(deviceId, FirstReport, "IMM_First");
        var second = MachineDescriptionApi.NewResult(deviceId, SecondReport, "IMM_Second");

        Assert.True(await consumer.HandleAsync(first, 1, CancellationToken.None));
        var stored = await StoredAsync(services, deviceId);
        Assert.NotNull(stored);
        Assert.Equal(FirstReport, stored.ReportTime);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(first), JsonNode.Parse(stored.Content)));

        Assert.True(await consumer.HandleAsync(second, 2, CancellationToken.None));
        stored = await StoredAsync(services, deviceId);
        Assert.NotNull(stored);
        Assert.Equal(SecondReport, stored.ReportTime);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(second), JsonNode.Parse(stored.Content)));
        Assert.Empty(logger.Entries);
    }

    [Fact]
    [Trait("Requirement", "FDS-MD-01.5")]
    [Trait("Requirement", "SDS-MD-10")]
    [Trait("Requirement", "SDS-MD-11")]
    [Trait("Requirement", "SDS-MD-12")]
    public async Task A_message_for_an_unknown_device_logs_a_Warning_is_acknowledged_and_stores_nothing()
    {
        var (service, _) = Start();
        await using var __ = service;
        await using var services = Services();
        var logger = new ListLogger<DiscoveryResultConsumer>();
        var deviceId = Guid.NewGuid();

        Assert.True(await Consumer(services, logger).HandleAsync(MachineDescriptionApi.NewResult(deviceId, FirstReport), 3, CancellationToken.None));

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains(deviceId.ToString(), entry.Message, StringComparison.Ordinal);
        Assert.Null(await StoredAsync(services, deviceId));
    }

    [Fact]
    [Trait("Requirement", "FDS-MD-01.5")]
    [Trait("Requirement", "SDS-MD-10")]
    [Trait("Requirement", "SDS-MD-12")]
    public async Task A_message_for_an_archived_device_logs_a_Warning_and_stores_nothing()
    {
        var (service, client) = Start();
        await using var _ = service;
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        using var delete = await client.DeleteAsync($"{DeviceApi.Devices}/{deviceId}");
        Assert.True(delete.IsSuccessStatusCode, $"Status {delete.StatusCode}");
        await using var services = Services();
        var logger = new ListLogger<DiscoveryResultConsumer>();

        Assert.True(await Consumer(services, logger).HandleAsync(MachineDescriptionApi.NewResult(deviceId, FirstReport), 4, CancellationToken.None));

        Assert.Equal(LogLevel.Warning, Assert.Single(logger.Entries).Level);
        Assert.Null(await StoredAsync(services, deviceId));
    }

    [Fact]
    [Trait("Requirement", "FDS-MD-01.9")]
    [Trait("Requirement", "SDS-MD-20")]
    public async Task A_message_for_a_disabled_device_is_stored()
    {
        var (service, client) = Start();
        await using var _ = service;
        var device = DeviceApi.NewDevice();
        device["isEnabled"] = false;
        var deviceId = await DeviceApi.CreateAsync(client, device);
        await using var services = Services();

        Assert.True(await Consumer(services, new ListLogger<DiscoveryResultConsumer>())
            .HandleAsync(MachineDescriptionApi.NewResult(deviceId, FirstReport), 5, CancellationToken.None));

        Assert.NotNull(await StoredAsync(services, deviceId));
    }

    [Fact]
    [Trait("Requirement", "FDS-MD-01.11")]
    [Trait("Requirement", "SDS-MD-32")]
    public async Task A_failed_save_logs_an_Error_rejects_the_message_and_keeps_the_previous_description()
    {
        var (service, client) = Start();
        await using var _ = service;
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        await using var working = Services();
        var first = MachineDescriptionApi.NewResult(deviceId, FirstReport);
        Assert.True(await Consumer(working, new ListLogger<DiscoveryResultConsumer>()).HandleAsync(first, 6, CancellationToken.None));
        await using var failing = Services(new FailingSaveInterceptor());
        var logger = new ListLogger<DiscoveryResultConsumer>();

        var acknowledge = await Consumer(failing, logger).HandleAsync(MachineDescriptionApi.NewResult(deviceId, SecondReport), 7, CancellationToken.None);

        Assert.False(acknowledge);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.IsType<InvalidOperationException>(entry.Exception);
        var stored = await StoredAsync(working, deviceId);
        Assert.NotNull(stored);
        Assert.Equal(FirstReport, stored.ReportTime);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(first), JsonNode.Parse(stored.Content)));
    }

    /// <summary>Makes every save fail, as a lost database connection would.</summary>
    private sealed class FailingSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Save failed in the test.");
    }
}
