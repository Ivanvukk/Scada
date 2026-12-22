using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Scada.EventService.IntegrationTests.Rig;
using Scada.EventService.Partitions;
using Scada.EventService.Schema;

namespace Scada.EventService.IntegrationTests;

/// <summary>
/// <see cref="PartitionMaintenanceService"/> on a fake clock.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class PartitionMaintenanceServiceTests(PostgresFixture postgres)
{
    private static async Task<TestDatabase> CreateSchemaOnlyAsync(PostgresFixture postgres)
    {
        var database = await TestDatabase.CreateEmptyAsync(postgres);
        await new SchemaInitializer(database.DataSource).RunAsync(CancellationToken.None);
        return database;
    }

    [Fact]
    [Trait("Requirement", "FDS-EVT-02.4")]
    [Trait("Requirement", "SDS-EVT-14")]
    [Trait("Requirement", "SDS-EVT-15")]
    [Trait("Requirement", "SDS-EVT-20")]
    [Trait("Requirement", "SDS-EVT-33")]
    [Trait("Requirement", "SDS-EVT-42")]
    public async Task Start_prepares_the_current_and_next_2_months_and_the_hourly_pass_moves_on()
    {
        await using var database = await CreateSchemaOnlyAsync(postgres);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
        var logger = new ListLogger<PartitionMaintenanceService>();
        using var service = new PartitionMaintenanceService(database.DataSource, clock, logger);

        await service.StartAsync(CancellationToken.None);
        await Eventually.HoldsAsync(
            async () => (await database.PartitionsAsync()).Count == 3,
            () => "three partitions after the first pass");
        Assert.Equal(["events_2026_12", "events_2027_01", "events_2027_02"], await database.PartitionsAsync());

        clock.SetUtcNow(new DateTimeOffset(2027, 1, 15, 9, 30, 0, TimeSpan.Zero));
        await Eventually.HoldsAsync(
            async () =>
            {
                // Each poll moves the clock 1 hour on, so the hourly timer fires however late it was created.
                clock.Advance(TimeSpan.FromHours(1));
                return (await database.PartitionsAsync()).Contains("events_2027_03");
            },
            () => "events_2027_03 after an hourly pass in January 2027");
        await service.StopAsync(CancellationToken.None);

        Assert.Equal(["events_2026_12", "events_2027_01", "events_2027_02", "events_2027_03"], await database.PartitionsAsync());
        var created = logger.Entries.Where(static entry => entry.Level == LogLevel.Information).Select(static entry => entry.Message).ToList();
        Assert.Equal(
            ["Created partition events_2026_12 of events", "Created partition events_2027_01 of events", "Created partition events_2027_02 of events", "Created partition events_2027_03 of events"],
            created);
    }

    [Theory]
    [InlineData("2026-12-31T23:59:59Z")]
    [InlineData("2027-01-31T23:59:59Z")]
    [Trait("Requirement", "FDS-EVT-02.4")]
    [Trait("Requirement", "SDS-EVT-15")]
    [Trait("Requirement", "SDS-EVT-33")]
    public async Task Writers_can_add_records_for_1_month_after_the_last_pass(string lastPass)
    {
        var stopped = DateTimeOffset.Parse(lastPass, System.Globalization.CultureInfo.InvariantCulture);
        await using var database = await TestDatabase.CreateAsync(postgres, stopped);

        await database.Writer().WriteAsync([Records.Event(Guid.NewGuid(), stopped.AddMonths(1).AddDays(1))], CancellationToken.None);

        Assert.Single(await database.QueryAsync("SELECT 1 FROM events"));
    }

    [Fact]
    [Trait("Requirement", "FDS-EVT-02.5")]
    [Trait("Requirement", "FDS-EVT-02.6")]
    [Trait("Requirement", "SDS-EVT-17")]
    [Trait("Requirement", "SDS-EVT-21")]
    [Trait("Requirement", "SDS-EVT-33")]
    [Trait("Requirement", "SDS-EVT-35")]
    public async Task Pass_drops_a_partition_by_its_bounds_once_its_whole_month_is_older_than_1_year()
    {
        await using var database = await CreateSchemaOnlyAsync(postgres);
        // A partition whose name says nothing about its bounds, so only pg_get_expr can tell its month.
        await database.ExecuteAsync("CREATE TABLE legacy_part PARTITION OF events FOR VALUES FROM ('2026-11-01 00:00:00+00') TO ('2026-12-01 00:00:00+00')");
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
        var logger = new ListLogger<PartitionMaintenanceService>();
        var service = new PartitionMaintenanceService(database.DataSource, clock, logger);
        await service.RunPassAsync(CancellationToken.None);
        var youngest = Records.Event(Guid.NewGuid(), new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.Zero));
        await database.Writer().WriteAsync(
            [Records.Event(Guid.NewGuid(), new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero)), Records.Event(Guid.NewGuid(), new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero)), youngest],
            CancellationToken.None);

        clock.SetUtcNow(new DateTimeOffset(2027, 11, 30, 23, 59, 59, TimeSpan.Zero));
        await service.RunPassAsync(CancellationToken.None);
        Assert.Contains("legacy_part", await database.PartitionsAsync());

        clock.SetUtcNow(new DateTimeOffset(2027, 12, 1, 0, 0, 0, TimeSpan.Zero));
        await service.RunPassAsync(CancellationToken.None);
        Assert.DoesNotContain("legacy_part", await database.PartitionsAsync());

        clock.SetUtcNow(youngest.DeviceTime.AddYears(1));
        await service.RunPassAsync(CancellationToken.None);
        Assert.Contains("events_2026_12", await database.PartitionsAsync());
        Assert.Equal(2, (await database.QueryAsync("SELECT 1 FROM events")).Count);

        clock.SetUtcNow(new DateTimeOffset(2028, 1, 1, 0, 0, 0, TimeSpan.Zero));
        await service.RunPassAsync(CancellationToken.None);
        Assert.DoesNotContain("events_2026_12", await database.PartitionsAsync());
        Assert.Empty(await database.QueryAsync("SELECT 1 FROM events"));

        // The removal boundary is the drop at the upper bound plus 1 year, asserted above.
        var dropped = logger.Entries.Where(static entry => entry.Message.StartsWith("Dropped", StringComparison.Ordinal)).ToList();
        Assert.Equal(["Dropped partition legacy_part of events", "Dropped partition events_2026_12 of events"], dropped.ConvertAll(static entry => entry.Message));
        Assert.All(dropped, static entry => Assert.Equal(LogLevel.Information, entry.Level));
    }

    [Fact]
    [Trait("Requirement", "FDS-EVT-01.1")]
    [Trait("Requirement", "SDS-EVT-19")]
    [Trait("Requirement", "SDS-EVT-22")]
    public async Task Failed_pass_is_logged_at_Error_and_stops_the_host()
    {
        await using var database = await TestDatabase.CreateEmptyAsync(postgres);
        var logger = new ListLogger<PartitionMaintenanceService>();
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton(database.DataSource);
        builder.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero)));
        builder.Services.AddSingleton<ILogger<PartitionMaintenanceService>>(logger);
        builder.Services.AddHostedService<PartitionMaintenanceService>();
        using var host = builder.Build();
        var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();

        await host.StartAsync();
        await Eventually.HoldsAsync(
            () => Task.FromResult(lifetime.ApplicationStopping.IsCancellationRequested),
            () => "host stopping after a failed pass");

        var entry = Assert.Single(logger.Entries, static entry => entry.Level == LogLevel.Error);
        var error = Assert.IsType<PostgresException>(entry.Exception);
        Assert.Equal(PostgresErrorCodes.UndefinedTable, error.SqlState);
    }
}
