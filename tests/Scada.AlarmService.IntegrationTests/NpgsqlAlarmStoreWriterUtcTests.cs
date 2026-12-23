using Npgsql;
using Scada.AlarmService.IntegrationTests.Rig;
using Scada.EventStore;

namespace Scada.AlarmService.IntegrationTests;

/// <summary>
/// <see cref="NpgsqlAlarmStoreWriter"/> argument checks that run before any database call.
/// </summary>
public sealed class NpgsqlAlarmStoreWriterUtcTests
{
    [Fact]
    [Trait("Requirement", "FDS-ALM-01.2")]
    [Trait("Requirement", "SDS-ALM-47")]
    public async Task Record_with_a_non_UTC_device_time_is_rejected_before_any_database_call()
    {
        // Nothing listens on port 1, so any connection attempt would fail with an NpgsqlException instead.
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Timeout=1");
        var writer = new NpgsqlAlarmStoreWriter(dataSource);
        var utc = Records.Alarm(Guid.NewGuid(), "cond-1", new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
        var local = utc with { DeviceTime = new DateTimeOffset(2026, 12, 15, 11, 0, 0, TimeSpan.FromHours(1)) };

        var error = await Assert.ThrowsAsync<ArgumentException>(() => writer.WriteAsync([utc, local], CancellationToken.None));

        Assert.Equal("records", error.ParamName);
    }
}
