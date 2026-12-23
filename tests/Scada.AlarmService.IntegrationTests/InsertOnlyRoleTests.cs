using Npgsql;
using Scada.AlarmService.IntegrationTests.Rig;
using Scada.EventStore;

namespace Scada.AlarmService.IntegrationTests;

/// <summary>
/// Role <c>alarms_writer</c>, which may only insert into <c>alarm_events</c>.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class InsertOnlyRoleTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("Requirement", "FDS-ALM-04.1")]
    [Trait("Requirement", "SDS-ALM-18")]
    [Trait("Requirement", "SDS-ALM-19")]
    [Trait("Requirement", "SDS-ALM-20")]
    [Trait("Requirement", "SDS-ALM-45")]
    [Trait("Requirement", "SDS-ALM-49")]
    public async Task Writer_login_can_add_records_but_cannot_change_remove_or_read_and_has_no_access_to_the_state()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        await using var writerSource = NpgsqlDataSource.Create(await postgres.CreateWriterLoginAsync(database.ConnectionString));
        var record = Records.Alarm(Guid.NewGuid(), "cond-1", Now);

        await new NpgsqlAlarmStoreWriter(writerSource).WriteAsync([record, record], CancellationToken.None);

        string[] denied =
        [
            "UPDATE alarm_events SET message = 'changed'",
            "DELETE FROM alarm_events",
            "TRUNCATE alarm_events",
            "SELECT count(*) FROM alarm_events",
            "SELECT count(*) FROM alarm_state",
            "INSERT INTO alarm_state (device_id, condition_id, active, severity, event_id, device_time, tx_id, sequence) VALUES (gen_random_uuid(), 'x', true, 1, 'e', now(), '1', 1)",
            "UPDATE alarm_state SET active = false",
            "DELETE FROM alarm_state",
            "SELECT count(*) FROM alarm_checkpoint",
            "UPDATE alarm_checkpoint SET sequence = 0",
        ];
        foreach (var sql in denied)
        {
            await using var command = writerSource.CreateCommand(sql);
            var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        }

        Assert.Equal<object?[]>([[record.EventId, "Overheat"]], await database.QueryAsync("SELECT event_id, message FROM alarm_events"));
        Assert.Equal<object?[]>([[false]], await database.QueryAsync("SELECT rolcanlogin FROM pg_roles WHERE rolname = 'alarms_writer'"));
        Assert.Equal<object?[]>(
            [[true]],
            await database.QueryAsync("SELECT bool_and(tableowner = current_user) FROM pg_tables WHERE tablename IN ('alarm_events', 'alarm_state', 'alarm_checkpoint')"));
        Assert.Equal<object?[]>(
            [["alarm_events", "INSERT"]],
            await database.QueryAsync("SELECT table_name, privilege_type FROM information_schema.role_table_grants WHERE grantee = 'alarms_writer'"));
    }
}
