---
title: Event history
level: SDS
area: EVT
project: Scada.EventService
parents: [event-history.fds.md]
status: Draft
owner: "@ivu"
version: 0.8.0
last_updated: 2026-12-26
---

# Event history — Software Design

The Event store is implemented by the [PROPOSED] ASP.NET Core host `Scada.EventService` (namespace `Scada.EventService`) and the [PROPOSED] shared class library `Scada.EventStore`, following [ADR-0004](../../../../docs/adr/0004-event-store-and-event-sourced-alarms.md) sections 2 and 3.

## Design

### Hosting and configuration
- ~~**SDS-EVT-01** (FDS-EVT-01.1) `Scada.EventService` shall be a .NET 10 worker service built with `Host.CreateApplicationBuilder`.~~ Replaced by SDS-EVT-34 (health endpoint needs a web host).
- **SDS-EVT-34** (FDS-EVT-01.1, 03.1) `Scada.EventService` [PROPOSED] shall be a .NET 10 minimal ASP.NET Core host built with `WebApplication.CreateBuilder`, hosting the schema initializer and the partition maintenance loop.
- ~~**SDS-EVT-02** (FDS-EVT-01.1) The EventService and `NpgsqlEventStoreWriter` shall read the Event store connection string from `ConnectionStrings:EventStore` [PROPOSED] of the service configuration.~~ Replaced by SDS-EVT-40 (2026-12-22, the writer takes a data source, SDS-EVT-30).
- **SDS-EVT-40** (FDS-EVT-01.1) The EventService shall read the Event store connection string from `ConnectionStrings:EventStore` of the service configuration.
- **SDS-EVT-03** (FDS-EVT-01.1) The EventService shall register one `NpgsqlDataSource` on that connection string and `TimeProvider.System` in dependency injection.

### Schema
- **SDS-EVT-04** (FDS-EVT-01.1, 01.7) `SchemaInitializer` [PROPOSED] shall run the numbered, idempotent SQL scripts embedded in the EventService through Npgsql at start-up, before the maintenance loop starts.
- **SDS-EVT-05** (FDS-EVT-01.7) Script `001-events.sql` [PROPOSED] shall create table `events`, range-partitioned by month on `device_time`, with the columns and types of ADR-0004 section 2.2.
- **SDS-EVT-41** (FDS-EVT-01.7) Script `001-events.sql` shall declare every column `NOT NULL` except `message`, `source_name`, `condition_id`, and `fields`.
- **SDS-EVT-60** (FDS-EVT-01.8) Script `001-events.sql` shall declare column `fields jsonb`, nullable and without a default, edited into the script in place (ADR-0005, ADR-0007).
- **SDS-EVT-44** (FDS-EVT-01.7) Script `001-events.sql` shall declare column `is_alarm boolean NOT NULL` [PROPOSED] without a default, edited into the script in place (ADR-0005).
- **SDS-EVT-06** (FDS-EVT-01.3) Column `recorded_time` shall be `NOT NULL DEFAULT now()`, so that the database sets the time of receipt.
- **SDS-EVT-07** (FDS-EVT-01.5) Column `sequence` shall be `bigint GENERATED ALWAYS AS IDENTITY`, so that the database orders records by insert.
- **SDS-EVT-08** (FDS-EVT-01.4) Table `events` shall have a unique key on `(device_id, event_id, device_time)`, which includes the partition key.
- **SDS-EVT-09** (FDS-EVT-01.6) Table `events` shall have no foreign key to any Device configuration table.
- **SDS-EVT-10** (FDS-EVT-01.7) Table `events` shall have a check constraint on `severity` between 1 and 1000 and none on `kind`.

### Health endpoint
- **SDS-EVT-36** (FDS-EVT-03.1) The project shall use `Microsoft.NET.Sdk.Web` [PROPOSED] and map `/health/live` [PROPOSED] with `MapHealthChecks`, as `HealthEndpoints` does in `src/Scada.OpcUaDeviceService/Diagnostics/HealthEndpoints.cs`.
- **SDS-EVT-37** (FDS-EVT-03.1) `/health/live` shall use a predicate that excludes every registered check, so that it reports live while the host runs.
- **SDS-EVT-38** (FDS-EVT-03.1) The listening port shall come from the standard ASP.NET Core configuration (`ASPNETCORE_URLS` or `Kestrel:Endpoints`), as in the device service.

### Insert-only role
- **SDS-EVT-11** (FDS-EVT-02.1) Script `001-events.sql` shall create the `NOLOGIN` group role `events_writer` [PROPOSED] if it does not exist.
- **SDS-EVT-12** (FDS-EVT-02.1) The script shall grant `events_writer` only `INSERT` on `events`, with no other privilege on any object.
- **SDS-EVT-13** (FDS-EVT-02.1) The EventService shall connect as the owner of `events`, while Writers connect as site-created login users that are members of `events_writer`.

### Partition maintenance
- **SDS-EVT-14** (FDS-EVT-02.4) `PartitionMaintenanceService` [PROPOSED], a `BackgroundService`, shall run one maintenance pass at start and then every 1 hour using a `PeriodicTimer` on `TimeProvider`.
- **SDS-EVT-15** (FDS-EVT-02.4) Each pass shall run `CREATE TABLE IF NOT EXISTS events_yyyy_MM PARTITION OF events FOR VALUES FROM … TO …` for the current and the next 2 UTC months.
- ~~**SDS-EVT-16** (FDS-EVT-02.2, 02.3) Each pass shall drop every partition whose upper bound is at or before the current UTC time minus 3 years.~~ Replaced by SDS-EVT-35 (retention is 1 year).
- **SDS-EVT-35** (FDS-EVT-02.5, 02.6) Each pass shall drop every partition whose upper bound is at or before the current UTC time minus 1 year.
- **SDS-EVT-17** (FDS-EVT-02.5, 02.6) The pass shall find partitions through `pg_inherits` and their bounds through `pg_get_expr(relpartbound, oid)`, and never from the partition name.
- **SDS-EVT-18** (FDS-EVT-01.1) Table `events` shall have no DEFAULT partition, so that an insert outside every partition fails.
- **SDS-EVT-19** (FDS-EVT-01.1) If a maintenance pass fails, then the service shall log the error and rethrow, which stops the host.

### Logging
- **SDS-EVT-20** (FDS-EVT-02.4) `PartitionMaintenanceService` shall log each created partition at Information through a `[LoggerMessage]` method.
- **SDS-EVT-42** (FDS-EVT-02.4) A pass shall log a partition as created only when its name was not among the partitions of `events` before the pass.
- **SDS-EVT-21** (FDS-EVT-02.6) `PartitionMaintenanceService` shall log each dropped partition at Information through a `[LoggerMessage]` method.
- **SDS-EVT-22** (FDS-EVT-01.1) `PartitionMaintenanceService` shall log a failed pass at Error through a `[LoggerMessage]` method that takes the exception.

### Shared library `Scada.EventStore`
- **SDS-EVT-23** (FDS-EVT-01.7) Class library `Scada.EventStore` [PROPOSED] shall hold `EventRecord`, `EventKind`, `IEventStoreWriter`, and `NpgsqlEventStoreWriter` for device services to reference.
- **SDS-EVT-24** (FDS-EVT-01.7) `EventRecord` [PROPOSED] shall be a record with the ADR-0004 section 2.2 columns except `sequence` and `recorded_time`, with nullable `message`, `source_name`, and `condition_id`.
- **SDS-EVT-61** (FDS-EVT-01.8) `EventRecord` shall get the last parameter `string? Fields = null`, the JSON object text of the Event-type-specific fields, so a constructor call without it keeps compiling.
- **SDS-EVT-45** (FDS-EVT-01.7) `EventRecord` shall have a non-nullable `bool IsAlarm` [PROPOSED] parameter, which every Writer sets.
- **SDS-EVT-25** (FDS-EVT-01.7) `EventKind` [PROPOSED] shall be an enum with `Device = 0` and `System = 1`, stored as `smallint`.
- **SDS-EVT-26** (FDS-EVT-01.1) `IEventStoreWriter` [PROPOSED] shall declare `Task WriteAsync(IReadOnlyList<EventRecord> records, CancellationToken ct)`.
- **SDS-EVT-27** (FDS-EVT-01.1, 01.5) `NpgsqlEventStoreWriter` shall insert the whole list in one `INSERT … SELECT FROM unnest(…) WITH ORDINALITY ORDER BY ordinality` statement, so that the batch commits as one transaction in list order.
- **SDS-EVT-28** (FDS-EVT-01.4) The insert statement shall end with `ON CONFLICT DO NOTHING` without a conflict target, which needs only the `INSERT` privilege.
- **SDS-EVT-29** (FDS-EVT-01.1) `NpgsqlEventStoreWriter` shall let every database exception reach the caller without retrying or queueing.
- **SDS-EVT-30** (FDS-EVT-01.1) `NpgsqlEventStoreWriter` shall take an `NpgsqlDataSource` and pass the `CancellationToken` to every Npgsql call.
- **SDS-EVT-43** (FDS-EVT-01.7) If a record's `DeviceTime` has a non-zero offset, then `NpgsqlEventStoreWriter` shall throw `ArgumentException` before any database call.
- **SDS-EVT-46** (FDS-EVT-01.7) `NpgsqlEventStoreWriter` shall insert `EventRecord.IsAlarm` into column `is_alarm` as an additional `unnest` array of `boolean`.
- **SDS-EVT-64** (FDS-EVT-01.8) If `EventRecord.Fields` is not null and not a JSON object, then `NpgsqlEventStoreWriter` shall throw `ArgumentException` before any database call, as SDS-EVT-43 does.
- **SDS-EVT-62** (FDS-EVT-01.8) `NpgsqlEventStoreWriter` shall insert `EventRecord.Fields` into column `fields` as an additional `unnest` array of type `NpgsqlDbType.Array | NpgsqlDbType.Jsonb`, with null as SQL NULL.

### Latest records endpoint
- **SDS-EVT-48** (FDS-EVT-04.1) Class `EventEndpoints` [PROPOSED] in `Endpoints/EventEndpoints.cs` shall map `GET /api/events/latest` through an extension that `Program.cs` calls beside `MapHealthEndpoints`.
- ~~**SDS-EVT-49** (FDS-EVT-04.1) The handler shall read from the registered `NpgsqlDataSource` with one `SELECT` over table `events`, with no filter on device.~~ Replaced by SDS-EVT-66 (FDS 0.6.0).
- **SDS-EVT-50** (FDS-EVT-04.1) The `SELECT` shall end with `ORDER BY device_time DESC` and the `LIMIT` of SDS-EVT-68.
- **SDS-EVT-51** (FDS-EVT-04.3) The `ORDER BY` shall continue with `sequence DESC`, which is the insert order of SDS-EVT-07.
- **SDS-EVT-57** (FDS-EVT-04.1, 04.3) Script `001-events.sql` shall create index `IF NOT EXISTS` on `events (device_time DESC, sequence DESC)` [PROPOSED], edited into the script in place (ADR-0005).
- ~~**SDS-EVT-52** (FDS-EVT-04.2) The handler shall answer HTTP 200 with a JSON array of objects with `deviceId`, `deviceTime`, `severity`, `eventTypeName`, `message`, and `isAlarm`, from the columns of the same names.~~ Replaced by SDS-EVT-69 (FDS 0.6.0).
- **SDS-EVT-53** (FDS-EVT-04.1) The handler shall pass the request `CancellationToken` to every Npgsql call and let a database exception reach the host, which answers HTTP 500.
- **SDS-EVT-66** (FDS-EVT-04.1, 04.4, 04.5) The handler shall read from the registered `NpgsqlDataSource` with one `SELECT`, filtered only by the given query parameters `deviceId` and `eventTypeName`.
- **SDS-EVT-67** (FDS-EVT-04.4, 04.5) Script `001-events.sql` shall create indexes `IF NOT EXISTS` on `events` for `device_id` and for `event_type_name`, each followed by `device_time DESC, sequence DESC`.
- **SDS-EVT-68** (FDS-EVT-04.1, 04.6) The query parameter `limit` shall set the `LIMIT`, with 100 when missing and HTTP 400 outside 1 to 100.
- **SDS-EVT-69** (FDS-EVT-04.7) The handler shall answer HTTP 200 with a JSON array of objects with `deviceId`, `deviceTime`, `severity`, `eventTypeName`, `message`, `isAlarm`, and `eventId`, from the columns of the same names.
- **SDS-EVT-70** (FDS-EVT-04.1) `Program.cs` shall allow the origins of `Cors:AllowedOrigins`, answer HTTP 400 for invalid parameters, and give errors CORS headers as SDS-TWT-18, with https://localhost:5105 as development address.

### Tests
- **SDS-EVT-54** (FDS-EVT-04.1, 04.3) Integration tests shall write records with different and equal device times and assert that `GET /api/events/latest` returns them by device time, then insert order, latest first.
- **SDS-EVT-55** (FDS-EVT-04.1) An integration test shall write 101 records and assert that the endpoint returns the 100 with the latest device time.
- ~~**SDS-EVT-56** (FDS-EVT-04.2) An integration test shall write one record and assert the six fields of the answer, with `message` null when absent.~~ Replaced by SDS-EVT-71 (FDS 0.6.0).
- **SDS-EVT-58** (FDS-EVT-04.1, 04.3) An integration test shall run the schema script and assert through `pg_indexes` that an index on `events (device_time DESC, sequence DESC)` exists.
- **SDS-EVT-59** (FDS-EVT-04.1) An integration test shall make the database fail and assert that `GET /api/events/latest` answers HTTP 500.
- **SDS-EVT-71** (FDS-EVT-04.7) An integration test shall write one record and assert the seven fields of the answer, with `message` null when absent.
- **SDS-EVT-72** (FDS-EVT-04.4, 04.5, 04.6) Integration tests shall assert the answer for each filter, both filters, and a limit, and HTTP 400 for invalid parameters.
- **SDS-EVT-73** (FDS-EVT-04.1) An integration test shall assert CORS headers for an allowed origin and none for another.
- **SDS-EVT-74** (FDS-EVT-04.4, 04.5) An integration test shall assert through `pg_indexes` that the indexes of SDS-EVT-67 exist.
- **SDS-EVT-47** (FDS-EVT-01.7) An integration test shall write one record with `IsAlarm` true and one with false and assert that column `is_alarm` holds each value as written.
- **SDS-EVT-63** (FDS-EVT-01.8) An integration test shall write one record with `Fields` and one without and assert that column `fields` holds the JSON object as written and SQL NULL.
- **SDS-EVT-65** (FDS-EVT-01.8) An integration test shall write a record whose `Fields` is a JSON array, a JSON string, and invalid JSON, and assert `ArgumentException` each time and no row written.
- **SDS-EVT-31** (FDS-EVT-01.1, 01.7, 01.3, 01.4, 01.5, 01.6) Integration test project `tests/Scada.EventService.IntegrationTests` [PROPOSED] shall run the schema script and `NpgsqlEventStoreWriter` against a Testcontainers PostgreSQL.
- **SDS-EVT-32** (FDS-EVT-02.1) Integration tests shall connect as a login granted `events_writer` and assert that `UPDATE` and `DELETE` on `events` are denied.
- **SDS-EVT-33** (FDS-EVT-02.4, 02.5, 02.6) Integration tests shall run `PartitionMaintenanceService` with a fake `TimeProvider` and assert which partitions exist after each pass.
- **SDS-EVT-39** (FDS-EVT-03.1) A test shall start the EventService host and assert that `GET /health/live` returns HTTP 200.

## Notes
- **UTC everywhere (SDS-EVT-43):** every Writer passes times in UTC (owner decision 2026-12-22). A non-UTC time is a programming error and fails at once, instead of a batch that the database refuses on every retry.
- **Test lines:** SDS-EVT-31, 32, 33, 39, 47, 54, 55, 58, 59, 63, and 71 to 74 describe tests, so they are traced by Requirement traits only, with no code comment.
- **Shared role (SDS-EVT-11):** `events_writer` exists once per PostgreSQL server, so two databases initialised at the same moment may race on creating it and one start-up fails (accepted risk, owner decision 2026-12-22).
- **Partitions ahead (FDS-EVT-02.4):** a pass runs at start and every hour, so while the service runs the partitions of the current and next 2 months exist. When it stops, they cover at least the rest of the next 2 months, also around February.
- **Retention (FDS-EVT-02.5, 02.6):** a partition is dropped only when its whole month is older than 1 year, so no record is removed early. The 35 days cover a 31-day month plus the 1-hour maintenance period.
- **Maintenance failure (FDS-EVT-01.1):** logging the error and stopping the host is an owner decision of 2026-12-22.
- **Order:** `sequence` is assigned in insert order and a batch is one statement. Concurrent writers may commit in any order (ADR-0004 section 5.3).

```csharp
public interface IEventStoreWriter
{
    Task WriteAsync(IReadOnlyList<EventRecord> records, CancellationToken ct);
}
```

## Open questions
None.

## Changelog
- 0.8.0 2026-12-26 @ivu — FDS 0.6.0: filters, limit, and indexes (66 to 68), event id (69), CORS for the Production UI (70), tests (71 to 74), 49, 52, 56 struck.
- 0.7.1 2026-12-24 @ivu — Editorial: 65 names an integration test, `[PROPOSED]` dropped on built 60, 61.
- 0.7.0 2026-12-23 @ivu — Accepted suggestion: writer rejects `Fields` that is not a JSON object (new 64, test 65).
- 0.6.0 2026-12-23 @ivu — FDS-EVT-01.8, ADR-0007: `fields` column (60, 41 edited), `EventRecord.Fields` (61), writer insert (62), test (63).
- 0.5.1 2026-12-23 @ivu — Owner decision 2026-12-23: index on events (57), tests for the index and for HTTP 500 (58, 59).
- 0.5.0 2026-12-23 @ivu — FDS-EVT-04, ADR-0006: latest records endpoint (48 to 53) and its tests (54 to 56).
- 0.4.0 2026-12-23 @ivu — ADR-0005: is_alarm column (44, 45, 46, 47 new). Citation FDS-EVT-01.2 re-pointed to 01.7 in 04, 05, 10, 23, 24, 25, 31, 41, 43.
- 0.3.0 2026-12-22 @ivu — Owner decision 2026-12-22: UTC only (43). Implementation details recorded: connection string read by the EventService only (40 replaces 02), NOT NULL columns (41), partition creation log rule (42), test-only lines (Notes).
- 0.2.1 2026-12-22 @ivu — Owner decision 2026-12-22: shared writer role race accepted (Notes).
- 0.2.0 2026-12-22 @ivu — Retention 1 year (SDS-EVT-35 replaces 16), web host (34 replaces 01), health endpoint (36–39), SDS-EVT-15 edited to 2 months ahead, 17, 21, 33 retraced.
- 0.1.0 2026-12-22 @ivu — Initial draft (ADR-0004 sections 2, 3).
