using Npgsql;
using Scada.EventService.IntegrationTests.Rig;
using Scada.EventStore;

namespace Scada.EventService.IntegrationTests;

/// <summary>
/// <see cref="NpgsqlEventStoreWriter"/> argument checks that run before any database call.
/// </summary>
public sealed class NpgsqlEventStoreWriterUtcTests
{
    [Fact]
    [Trait("Requirement", "FDS-EVT-01.7")]
    [Trait("Requirement", "SDS-EVT-43")]
    public async Task Record_with_a_non_UTC_device_time_is_rejected_before_any_database_call()
    {
        // Nothing listens on port 1, so any connection attempt would fail with an NpgsqlException instead.
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Timeout=1");
        var writer = new NpgsqlEventStoreWriter(dataSource);
        var utc = Records.Event(Guid.NewGuid(), new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
        var local = utc with { DeviceTime = new DateTimeOffset(2026, 12, 15, 11, 0, 0, TimeSpan.FromHours(1)) };

        var error = await Assert.ThrowsAsync<ArgumentException>(() => writer.WriteAsync([utc, local], CancellationToken.None));

        Assert.Equal("records", error.ParamName);
    }
}
