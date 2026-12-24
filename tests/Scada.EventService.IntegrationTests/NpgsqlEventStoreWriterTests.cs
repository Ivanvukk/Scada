using System.Text.Json.Nodes;
using Npgsql;
using Scada.EventService.IntegrationTests.Rig;
using Scada.EventStore;

namespace Scada.EventService.IntegrationTests;

/// <summary>
/// <see cref="NpgsqlEventStoreWriter"/> against table <c>events</c>.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class NpgsqlEventStoreWriterTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("Requirement", "FDS-EVT-01.1")]
    [Trait("Requirement", "FDS-EVT-01.7")]
    [Trait("Requirement", "FDS-EVT-01.3")]
    [Trait("Requirement", "FDS-EVT-01.6")]
    [Trait("Requirement", "SDS-EVT-06")]
    [Trait("Requirement", "SDS-EVT-09")]
    [Trait("Requirement", "SDS-EVT-24")]
    [Trait("Requirement", "SDS-EVT-25")]
    [Trait("Requirement", "SDS-EVT-27")]
    [Trait("Requirement", "SDS-EVT-31")]
    public async Task Record_of_an_unconfigured_device_is_kept_with_every_field_and_the_receipt_time()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceTime = new DateTimeOffset(2026, 12, 14, 8, 30, 15, 123, TimeSpan.Zero);
        var full = new EventRecord(Guid.NewGuid(), EventKind.System, "evt-1", "nsu=urn:x;i=7", "AlarmType", deviceTime, 1000, "Overheat", "Heater", "cond-1", true);
        var minimal = new EventRecord(Guid.NewGuid(), EventKind.Device, "evt-2", "nsu=urn:x;i=8", "BaseEventType", deviceTime, 1, null, null, null, false);
        var before = (DateTime)(await database.QueryAsync("SELECT clock_timestamp()"))[0][0]!;

        await database.Writer().WriteAsync([full, minimal], CancellationToken.None);

        var after = (DateTime)(await database.QueryAsync("SELECT clock_timestamp()"))[0][0]!;
        var rows = await database.QueryAsync("""
            SELECT device_id, kind, event_id, event_type, event_type_name, device_time, severity, message, source_name, condition_id, recorded_time
            FROM events ORDER BY sequence
            """);
        Assert.Equal(2, rows.Count);
        Assert.Equal([full.DeviceId, (short)1, "evt-1", "nsu=urn:x;i=7", "AlarmType", deviceTime.UtcDateTime, (short)1000, "Overheat", "Heater", "cond-1"], rows[0][..10]);
        Assert.Equal([minimal.DeviceId, (short)0, "evt-2", "nsu=urn:x;i=8", "BaseEventType", deviceTime.UtcDateTime, (short)1, null, null, null], rows[1][..10]);
        Assert.InRange((DateTime)rows[0][10]!, before, after);
    }

    [Fact]
    [Trait("Requirement", "FDS-EVT-01.7")]
    [Trait("Requirement", "SDS-EVT-44")]
    [Trait("Requirement", "SDS-EVT-45")]
    [Trait("Requirement", "SDS-EVT-46")]
    [Trait("Requirement", "SDS-EVT-47")]
    public async Task Alarm_flag_is_kept_as_written()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceId = Guid.NewGuid();
        var alarm = Records.Event(deviceId, Now, "evt-alarm") with { IsAlarm = true };
        var noAlarm = Records.Event(deviceId, Now, "evt-plain") with { IsAlarm = false };

        await database.Writer().WriteAsync([alarm, noAlarm], CancellationToken.None);

        var rows = await database.QueryAsync("SELECT event_id, is_alarm FROM events ORDER BY sequence");
        Assert.Equal<object?[]>([["evt-alarm", true], ["evt-plain", false]], rows);
    }

    [Fact]
    [Trait("Requirement", "FDS-EVT-01.8")]
    [Trait("Requirement", "SDS-EVT-41")]
    [Trait("Requirement", "SDS-EVT-60")]
    [Trait("Requirement", "SDS-EVT-61")]
    [Trait("Requirement", "SDS-EVT-62")]
    [Trait("Requirement", "SDS-EVT-63")]
    public async Task Fields_are_kept_as_written_and_absent_fields_as_null()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceId = Guid.NewGuid();
        const string written = """{"HelpText":"Check heater zone 3","Status":2,"Classification":{"Code":7}}""";
        var withFields = Records.Event(deviceId, Now, "evt-fields") with { Fields = written };
        var withoutFields = Records.Event(deviceId, Now, "evt-plain");

        await database.Writer().WriteAsync([withFields, withoutFields], CancellationToken.None);

        var rows = await database.QueryAsync("SELECT event_id, fields::text FROM events ORDER BY sequence");
        Assert.Equal(2, rows.Count);
        Assert.Equal("evt-fields", rows[0][0]);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(written), JsonNode.Parse((string)rows[0][1]!)));
        Assert.Equal<object?[]>(["evt-plain", null], rows[1]);
    }

    [Theory]
    [InlineData("""[{"Status":2}]""")]
    [InlineData("\"Check heater\"")]
    [InlineData("""{"Status":""")]
    [Trait("Requirement", "FDS-EVT-01.8")]
    [Trait("Requirement", "SDS-EVT-64")]
    [Trait("Requirement", "SDS-EVT-65")]
    public async Task Fields_that_are_not_a_JSON_object_are_rejected_and_nothing_is_written(string fields)
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceId = Guid.NewGuid();
        var valid = Records.Event(deviceId, Now, "evt-valid");
        var invalid = Records.Event(deviceId, Now, "evt-invalid") with { Fields = fields };

        var error = await Assert.ThrowsAsync<ArgumentException>(() => database.Writer().WriteAsync([valid, invalid], CancellationToken.None));

        Assert.Equal("records", error.ParamName);
        Assert.Empty(await database.QueryAsync("SELECT 1 FROM events"));
    }

    [Fact]
    [Trait("Requirement", "FDS-EVT-01.4")]
    [Trait("Requirement", "SDS-EVT-08")]
    [Trait("Requirement", "SDS-EVT-28")]
    [Trait("Requirement", "SDS-EVT-31")]
    public async Task Record_with_the_key_of_a_kept_record_is_kept_only_once()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceId = Guid.NewGuid();
        var first = Records.Event(deviceId, Now, "evt-1", "first");
        var other = Records.Event(deviceId, Now, "evt-2");
        var writer = database.Writer();

        await writer.WriteAsync([first], CancellationToken.None);
        await writer.WriteAsync([first with { Message = "again" }, other, other with { Message = "twice in one batch" }], CancellationToken.None);

        var rows = await database.QueryAsync("SELECT event_id, message FROM events ORDER BY sequence");
        Assert.Equal<object?[]>([["evt-1", "first"], ["evt-2", "Door open"]], rows);
    }

    [Fact]
    [Trait("Requirement", "FDS-EVT-01.5")]
    [Trait("Requirement", "SDS-EVT-07")]
    [Trait("Requirement", "SDS-EVT-27")]
    [Trait("Requirement", "SDS-EVT-31")]
    public async Task Records_are_kept_in_the_order_of_the_list()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceId = Guid.NewGuid();
        var records = new List<EventRecord>();
        for (var i = 0; i < 200; i++)
        {
            // Device times run backwards and event ids are random, so only the list order can explain the stored order.
            records.Add(Records.Event(deviceId, Now.AddSeconds(-i)));
        }

        await database.Writer().WriteAsync(records, CancellationToken.None);

        var rows = await database.QueryAsync("SELECT event_id FROM events ORDER BY sequence");
        Assert.Equal(records.ConvertAll(static record => (object?)record.EventId), rows.ConvertAll(static row => row[0]));
    }

    [Fact]
    [Trait("Requirement", "FDS-EVT-01.1")]
    [Trait("Requirement", "FDS-EVT-01.7")]
    [Trait("Requirement", "SDS-EVT-10")]
    [Trait("Requirement", "SDS-EVT-27")]
    [Trait("Requirement", "SDS-EVT-29")]
    [Trait("Requirement", "SDS-EVT-31")]
    public async Task Batch_with_a_severity_outside_1_to_1000_fails_as_a_whole_and_kind_is_not_checked()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        var deviceId = Guid.NewGuid();
        var writer = database.Writer();

        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            writer.WriteAsync([Records.Event(deviceId, Now), Records.Event(deviceId, Now) with { Severity = 1001 }], CancellationToken.None));
        await writer.WriteAsync([Records.Event(deviceId, Now) with { Kind = (EventKind)7 }], CancellationToken.None);

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        var rows = await database.QueryAsync("SELECT kind FROM events");
        Assert.Equal((short)7, Assert.Single(rows)[0]);
    }

    [Fact]
    [Trait("Requirement", "FDS-EVT-01.1")]
    [Trait("Requirement", "SDS-EVT-18")]
    [Trait("Requirement", "SDS-EVT-29")]
    [Trait("Requirement", "SDS-EVT-31")]
    public async Task Insert_outside_every_partition_fails_to_the_caller()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);

        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            database.Writer().WriteAsync([Records.Event(Guid.NewGuid(), Now.AddYears(-5))], CancellationToken.None));

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
    }
}
