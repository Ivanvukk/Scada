using Npgsql;
using Scada.EventService.IntegrationTests.Rig;
using Scada.EventStore;

namespace Scada.EventService.IntegrationTests;

/// <summary>
/// Role <c>events_writer</c>, which may only insert into <c>events</c>.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class InsertOnlyRoleTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("Requirement", "FDS-EVT-02.1")]
    [Trait("Requirement", "SDS-EVT-11")]
    [Trait("Requirement", "SDS-EVT-12")]
    [Trait("Requirement", "SDS-EVT-13")]
    [Trait("Requirement", "SDS-EVT-28")]
    [Trait("Requirement", "SDS-EVT-32")]
    public async Task Writer_login_can_add_records_but_UPDATE_DELETE_and_SELECT_are_denied()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, Now);
        await using var writerSource = NpgsqlDataSource.Create(await postgres.CreateWriterLoginAsync(database.ConnectionString));
        var record = Records.Event(Guid.NewGuid(), Now);

        await new NpgsqlEventStoreWriter(writerSource).WriteAsync([record, record], CancellationToken.None);

        foreach (var sql in new[] { "UPDATE events SET message = 'changed'", "DELETE FROM events", "TRUNCATE events", "SELECT count(*) FROM events" })
        {
            await using var command = writerSource.CreateCommand(sql);
            var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        }

        Assert.Equal<object?[]>([[record.EventId, "Door open"]], await database.QueryAsync("SELECT event_id, message FROM events"));
        Assert.Equal<object?[]>([[false]], await database.QueryAsync("SELECT rolcanlogin FROM pg_roles WHERE rolname = 'events_writer'"));
        Assert.Equal<object?[]>([[true]], await database.QueryAsync("SELECT tableowner = current_user FROM pg_tables WHERE tablename = 'events'"));
        Assert.Equal<object?[]>(
            [["INSERT"]],
            await database.QueryAsync("SELECT privilege_type FROM information_schema.role_table_grants WHERE grantee = 'events_writer'"));
    }
}
