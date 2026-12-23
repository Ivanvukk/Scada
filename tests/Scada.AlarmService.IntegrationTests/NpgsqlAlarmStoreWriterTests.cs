using Npgsql;
using Scada.AlarmService.IntegrationTests.Rig;
using Scada.EventStore;

namespace Scada.AlarmService.IntegrationTests;

/// <summary>
/// <see cref="NpgsqlAlarmStoreWriter"/> against table <c>alarm_events</c>.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class NpgsqlAlarmStoreWriterTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("Requirement", "FDS-ALM-01.1")]
    [Trait("Requirement", "FDS-ALM-01.2")]
    [Trait("Requirement", "FDS-ALM-01.3")]
    [Trait("Requirement", "FDS-ALM-01.6")]
    [Trait("Requirement", "SDS-ALM-08")]
    [Trait("Requirement", "SDS-ALM-11")]
    [Trait("Requirement", "SDS-ALM-40")]
    [Trait("Requirement", "SDS-ALM-41")]
    [Trait("Requirement", "SDS-ALM-42")]
    [Trait("Requirement", "SDS-ALM-43")]
    [Trait("Requirement", "SDS-ALM-44")]
    [Trait("Requirement", "SDS-ALM-48")]
    public async Task Record_of_an_unconfigured_device_is_kept_with_every_field_and_the_receipt_time()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceTime = new DateTimeOffset(2026, 12, 14, 8, 30, 15, 123, TimeSpan.Zero);
        var device = new AlarmRecord(Guid.NewGuid(), EventKind.Device, "evt-1", "nsu=urn:x;i=7", "AlarmConditionType", deviceTime, 1000, "Overheat", "Heater", "nsu=urn:x;s=Heater.Overheat", true);
        var system = new AlarmRecord(Guid.NewGuid(), EventKind.System, "evt-2", "nsu=urn:x;i=8", "SystemAlarm", deviceTime, 1, null, null, "connection-lost", false);
        var before = (DateTime)(await database.QueryAsync("SELECT clock_timestamp()"))[0][0]!;

        IAlarmStoreWriter writer = database.Writer();
        await writer.WriteAsync([device, system], CancellationToken.None);

        var after = (DateTime)(await database.QueryAsync("SELECT clock_timestamp()"))[0][0]!;
        var rows = await database.QueryAsync("""
            SELECT device_id, kind, event_id, event_type, event_type_name, device_time, severity, message, source_name, condition_id, active, recorded_time
            FROM alarm_events ORDER BY sequence
            """);
        Assert.Equal(2, rows.Count);
        Assert.Equal([device.DeviceId, (short)0, "evt-1", "nsu=urn:x;i=7", "AlarmConditionType", deviceTime.UtcDateTime, (short)1000, "Overheat", "Heater", "nsu=urn:x;s=Heater.Overheat", true], rows[0][..11]);
        Assert.Equal([system.DeviceId, (short)1, "evt-2", "nsu=urn:x;i=8", "SystemAlarm", deviceTime.UtcDateTime, (short)1, null, null, "connection-lost", false], rows[1][..11]);
        Assert.InRange((DateTime)rows[0][11]!, before, after);
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-01.4")]
    [Trait("Requirement", "SDS-ALM-10")]
    [Trait("Requirement", "SDS-ALM-45")]
    [Trait("Requirement", "SDS-ALM-48")]
    public async Task Record_with_the_key_of_a_kept_record_is_kept_only_once()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceId = Guid.NewGuid();
        var first = Records.Alarm(deviceId, "cond-1", Now, eventId: "evt-1", message: "first");
        var other = Records.Alarm(deviceId, "cond-1", Now, eventId: "evt-2");
        var writer = database.Writer();

        await writer.WriteAsync([first], CancellationToken.None);
        await writer.WriteAsync([first with { Message = "again", Active = false }, other, other with { Message = "twice in one batch" }], CancellationToken.None);

        var rows = await database.QueryAsync("SELECT event_id, message, active FROM alarm_events ORDER BY sequence");
        Assert.Equal<object?[]>([["evt-1", "first", true], ["evt-2", "Overheat", true]], rows);
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-01.5")]
    [Trait("Requirement", "SDS-ALM-09")]
    [Trait("Requirement", "SDS-ALM-44")]
    [Trait("Requirement", "SDS-ALM-48")]
    public async Task Records_are_kept_in_the_order_of_the_list()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceId = Guid.NewGuid();
        var records = new List<AlarmRecord>();
        for (var i = 0; i < 200; i++)
        {
            // Device times run backwards and event ids are random, so only the list order can explain the stored order.
            records.Add(Records.Alarm(deviceId, "cond-1", Now.AddSeconds(-i), active: i % 2 == 0));
        }

        await database.Writer().WriteAsync(records, CancellationToken.None);

        var rows = await database.QueryAsync("SELECT event_id FROM alarm_events ORDER BY sequence");
        Assert.Equal(records.ConvertAll(static record => (object?)record.EventId), rows.ConvertAll(static row => row[0]));
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-01.1")]
    [Trait("Requirement", "SDS-ALM-12")]
    [Trait("Requirement", "SDS-ALM-46")]
    [Trait("Requirement", "SDS-ALM-48")]
    public async Task Insert_outside_every_partition_fails_to_the_caller()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);

        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            database.Writer().WriteAsync([Records.Alarm(Guid.NewGuid(), "cond-1", Now.AddYears(-5))], CancellationToken.None));

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
    }
}
