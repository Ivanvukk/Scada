---
title: Alarm state
level: SDS
area: ALM
project: Scada.AlarmService
parents: [alarm-state.fds.md]
status: Draft
owner: "@ivu"
version: 0.4.0
last_updated: 2026-12-26
---

# Alarm state — Software Design

The alarm store and the alarm state are implemented by the [PROPOSED] ASP.NET Core host `Scada.AlarmService` (namespace `Scada.AlarmService`) and the existing class library `Scada.EventStore`, following [ADR-0004](../../../../docs/adr/0004-event-store-and-event-sourced-alarms.md) sections 3, 4, and 5, and mirroring [event-history.sds.md](../../../Scada.EventService/docs/specs/event-history.sds.md).

## Design

### Hosting and configuration
- **SDS-ALM-01** (FDS-ALM-01.1, 05.1) `Scada.AlarmService` [PROPOSED] shall be a .NET 10 minimal ASP.NET Core host built with `WebApplication.CreateBuilder`, hosting the schema initializer, the maintenance loop, and the projector.
- **SDS-ALM-02** (FDS-ALM-01.1) The AlarmService shall read the alarm store connection string from `ConnectionStrings:AlarmStore` [PROPOSED] of the service configuration.
- **SDS-ALM-03** (FDS-ALM-01.1) The AlarmService shall register in dependency injection one `NpgsqlDataSource` created on that connection string, `TimeProvider.System`, and the `SchemaInitializer`, all as singletons.
- **SDS-ALM-04** (FDS-ALM-01.1) If `ConnectionStrings:AlarmStore` is missing, then the AlarmService shall throw at start-up before any database call.

### Schema
- **SDS-ALM-05** (FDS-ALM-01.1, 01.2) `SchemaInitializer` [PROPOSED] shall run the numbered, idempotent SQL scripts embedded in the AlarmService through Npgsql at start-up, before the maintenance loop and projector start.
- **SDS-ALM-06** (FDS-ALM-01.2) Script `001-alarm-events.sql` [PROPOSED] shall create table `alarm_events`, range-partitioned by month on `device_time`, with the columns of table `events` except `is_alarm`, plus `active boolean NOT NULL`.
- **SDS-ALM-07** (FDS-ALM-01.2, 01.7) Table `alarm_events` shall declare column `condition_id` as `NOT NULL`, as it identifies the alarm.
- **SDS-ALM-08** (FDS-ALM-01.3) Column `recorded_time` shall be `NOT NULL DEFAULT now()`, so that the database sets the time of receipt.
- **SDS-ALM-09** (FDS-ALM-01.5) Column `sequence` shall be `bigint GENERATED ALWAYS AS IDENTITY`, so that the database orders records by insert.
- **SDS-ALM-10** (FDS-ALM-01.4) Table `alarm_events` shall have a unique key on `(device_id, event_id, device_time)`, which includes the partition key.
- **SDS-ALM-11** (FDS-ALM-01.6) Table `alarm_events` shall have no foreign key to any Device configuration table.
- **SDS-ALM-12** (FDS-ALM-01.1) Table `alarm_events` shall have no DEFAULT partition, so that an insert outside every partition fails.
- **SDS-ALM-13** (FDS-ALM-02.4, 02.5) Table `alarm_events` shall have column `tx_id xid8 NOT NULL DEFAULT pg_current_xact_id()`, which records the transaction that inserted the row.
- **SDS-ALM-14** (FDS-ALM-02.4) Table `alarm_events` shall have an index on `(tx_id, sequence)` for the projector query.
- **SDS-ALM-15** (FDS-ALM-02.1, 02.6, 02.3) Script `002-alarm-state.sql` [PROPOSED] shall create table `alarm_state` [PROPOSED] with primary key `(device_id, condition_id)`.
- **SDS-ALM-16** (FDS-ALM-02.1, 02.6) Table `alarm_state` shall hold `active`, `severity`, `message`, `event_id`, `device_time`, and the `tx_id` and `sequence` of its latest handled record.
- **SDS-ALM-17** (FDS-ALM-03.1, 03.2, 03.3) Script `002-alarm-state.sql` shall create a one-row table `alarm_checkpoint` [PROPOSED] holding the `tx_id` and `sequence` of the last handled record, initially `(0, 0)`.

### Insert-only role
- **SDS-ALM-18** (FDS-ALM-04.1) Script `001-alarm-events.sql` shall create the `NOLOGIN` group role `alarms_writer` [PROPOSED] if it does not exist.
- **SDS-ALM-19** (FDS-ALM-04.1) The script shall grant `alarms_writer` only `INSERT` on `alarm_events`, with no other privilege on any object, in particular none on `alarm_state` and `alarm_checkpoint`.
- **SDS-ALM-20** (FDS-ALM-04.1) The AlarmService shall connect as the owner of the tables, while Writers connect as site-created login users that are members of `alarms_writer`.

### Health endpoint
- **SDS-ALM-21** (FDS-ALM-05.1) The project shall use `Microsoft.NET.Sdk.Web` and map `/health/live` with `MapHealthChecks` as `src/Scada.EventService/Diagnostics/HealthEndpoints.cs` does.
- **SDS-ALM-22** (FDS-ALM-05.1) `/health/live` shall use a predicate that excludes every registered check, so that it reports live while the host runs.

### Partition maintenance
- **SDS-ALM-23** (FDS-ALM-04.4) `PartitionMaintenanceService` [PROPOSED], a `BackgroundService`, shall run one pass at start and then every 1 hour using a `PeriodicTimer` on `TimeProvider`.
- **SDS-ALM-24** (FDS-ALM-04.4) Each pass shall run `CREATE TABLE IF NOT EXISTS alarm_events_yyyy_MM PARTITION OF alarm_events FOR VALUES FROM … TO …` for the current and the next 2 UTC months.
- **SDS-ALM-25** (FDS-ALM-04.2, 04.3) Each pass shall drop every partition whose upper bound is at or before the current UTC time minus 1 year.
- **SDS-ALM-26** (FDS-ALM-04.2, 04.3) The pass shall find partitions through `pg_inherits` and their bounds through `pg_get_expr(relpartbound, oid)`, and never from the partition name.
- **SDS-ALM-27** (FDS-ALM-04.4) If a maintenance pass fails, then the service shall log the error at Error and rethrow, which stops the host.

### Projection
- **SDS-ALM-28** (FDS-ALM-02.4, 02.5) `AlarmProjectionService` [PROPOSED], a `BackgroundService`, shall poll every 1000 ms [PROPOSED] using a `PeriodicTimer` on `TimeProvider`.
- **SDS-ALM-29** (FDS-ALM-02.4, 02.5) Each poll shall read up to 500 [PROPOSED] rows of `alarm_events` with `(tx_id, sequence)` greater than the checkpoint, ordered by `(tx_id, sequence)`.
- **SDS-ALM-30** (FDS-ALM-02.5) The read shall include only rows with `tx_id < pg_snapshot_xmin(pg_current_snapshot())`, so that every transaction that could still add an earlier row has finished.
- **SDS-ALM-31** (FDS-ALM-02.1, 02.6, 02.3) For each row in order, the projector shall upsert the `alarm_state` row of `(device_id, condition_id)` from that row, so that the latest handled record wins.
- **SDS-ALM-32** (FDS-ALM-02.4, 03.1, 03.2, 03.3) `AlarmProjectionService.PollAsync` shall read the checkpoint `FOR UPDATE`, then write all upserts of the batch and the new checkpoint in one transaction, so that a restart continues without loss or repeat.
- **SDS-ALM-33** (FDS-ALM-03.1, 03.2, 03.3) At start, the projector shall read the checkpoint from `alarm_checkpoint` and continue after it.
- **SDS-ALM-34** (FDS-ALM-03.4) `AlarmProjectionService` shall have an internal method `RebuildAsync` that resets the checkpoint to `(0, 0)`, then truncates `alarm_state`, in one transaction, so the next polls replay all rows.
- **SDS-ALM-35** (FDS-ALM-02.4) If a poll fails, then the projector shall log the error at Error and rethrow, which stops the host.

### Logging
- **SDS-ALM-36** (FDS-ALM-04.4, 04.3) `PartitionMaintenanceService` shall log each created and each dropped partition at Information through a `[LoggerMessage]` method.
- **SDS-ALM-37** (FDS-ALM-04.4) A pass shall log a partition as created only when its name was not among the partitions of `alarm_events` before the pass.
- **SDS-ALM-38** (FDS-ALM-04.4, 02.4) `PartitionMaintenanceService` and `AlarmProjectionService` shall log a failure at Error through a `[LoggerMessage]` method that takes the exception.
- **SDS-ALM-39** (FDS-ALM-03.4) `AlarmProjectionService` shall log a rebuild at Information through a `[LoggerMessage]` method.

### Shared library `Scada.EventStore`
- **SDS-ALM-40** (FDS-ALM-01.2) Class library `Scada.EventStore` shall additionally hold `AlarmRecord` [PROPOSED], `IAlarmStoreWriter` [PROPOSED], and `NpgsqlAlarmStoreWriter` [PROPOSED] for device services.
- **SDS-ALM-41** (FDS-ALM-01.2) `AlarmRecord` shall be a record with the properties of `EventRecord` except `IsAlarm`, plus `bool Active`, where `ConditionId` is the alarm identity and `EventId` is the Change id.
- **SDS-ALM-42** (FDS-ALM-01.2) `ConditionId` shall hold the Condition NodeId for a device alarm and a fixed cause key for a System alarm.
- **SDS-ALM-43** (FDS-ALM-01.1) `IAlarmStoreWriter` shall declare `Task WriteAsync(IReadOnlyList<AlarmRecord> records, CancellationToken ct)`.
- **SDS-ALM-44** (FDS-ALM-01.1, 01.5) `NpgsqlAlarmStoreWriter` shall insert the whole list in one `INSERT … SELECT FROM unnest(…) WITH ORDINALITY ORDER BY ordinality` statement, as `NpgsqlEventStoreWriter` does.
- **SDS-ALM-45** (FDS-ALM-01.4) The insert statement shall end with `ON CONFLICT DO NOTHING` without a conflict target, which needs only the `INSERT` privilege.
- **SDS-ALM-46** (FDS-ALM-01.1) `NpgsqlAlarmStoreWriter` shall take an `NpgsqlDataSource`, pass the `CancellationToken` to every Npgsql call, and let every database exception reach the caller.
- **SDS-ALM-47** (FDS-ALM-01.2) If a record's `DeviceTime` has a non-zero offset, then `NpgsqlAlarmStoreWriter` shall throw `ArgumentException` before any database call.

### Kind in the alarm state
- **SDS-ALM-57** (FDS-ALM-06.2) Script `002-alarm-state.sql` shall declare column `kind smallint NOT NULL` [PROPOSED] in `alarm_state`, edited into the script in place (ADR-0005).
- **SDS-ALM-58** (FDS-ALM-06.2) `AlarmProjectionService` shall read `kind` from `alarm_events` and copy it into `alarm_state`, also in the `DO UPDATE` branch of the upsert.

### Active alarms endpoint
- **SDS-ALM-59** (FDS-ALM-06.1) Class `AlarmEndpoints` [PROPOSED] in `Endpoints/AlarmEndpoints.cs` shall map `GET /api/alarms/active` through an extension that `Program.cs` calls beside `MapHealthEndpoints`.
- **SDS-ALM-60** (FDS-ALM-06.1) The handler shall read from the registered `NpgsqlDataSource` with one `SELECT` over `alarm_state` where `active` is true, with no filter on device.
- ~~**SDS-ALM-61** (FDS-ALM-06.1) The `SELECT` shall end with `ORDER BY device_time DESC` and `LIMIT 100`.~~ Replaced by SDS-ALM-67 (tie order).
- **SDS-ALM-67** (FDS-ALM-06.1, 06.3) The `SELECT` shall end with `ORDER BY device_time DESC, tx_id DESC, sequence DESC` and `LIMIT 100`, using the `tx_id` and `sequence` of SDS-ALM-16.
- **SDS-ALM-62** (FDS-ALM-06.2) The handler shall answer HTTP 200 with a JSON array of objects with `deviceId`, `kind` as integer, `severity`, `message`, and `deviceTime`, from the columns of the same names.
- **SDS-ALM-63** (FDS-ALM-06.1) The handler shall pass the request `CancellationToken` to every Npgsql call and let a database exception reach the host, which answers HTTP 500.

### Latest alarms endpoint
- **SDS-ALM-69** (FDS-ALM-07.1, 07.3) `AlarmEndpoints` shall map `GET /api/alarms/latest`, read `alarm_state` of the required query parameter `deviceId`, and order by `device_time DESC, tx_id DESC, sequence DESC`.
- **SDS-ALM-70** (FDS-ALM-07.4) The query parameter `limit` shall set the `LIMIT`, with 100 when missing and HTTP 400 outside 1 to 100.
- **SDS-ALM-71** (FDS-ALM-07.2) The handler shall answer HTTP 200 with a JSON array of objects with `deviceId`, `conditionId`, `active`, `severity`, `message`, and `deviceTime`, from the columns of the same names.
- **SDS-ALM-72** (FDS-ALM-07.1) `Program.cs` shall allow the origins of `Cors:AllowedOrigins`, answer HTTP 400 for invalid parameters, and give errors CORS headers as SDS-TWT-18, with https://localhost:5106 as development address.

### Tests
- **SDS-ALM-64** (FDS-ALM-06.1) Integration tests shall project active and inactive alarms and assert that `GET /api/alarms/active` returns only the active ones, latest device time first.
- **SDS-ALM-65** (FDS-ALM-06.1) An integration test shall project 101 active alarms and assert that the endpoint returns the 100 with the latest device time.
- **SDS-ALM-66** (FDS-ALM-06.2) An integration test shall project a device alarm and a System alarm and assert the five fields of each, with `kind` as written.
- **SDS-ALM-68** (FDS-ALM-06.3) An integration test shall project active alarms with equal device times and assert that the endpoint returns them in descending `(tx_id, sequence)` order.
- **SDS-ALM-73** (FDS-ALM-07.1, 07.2, 07.3, 07.4) Integration tests shall project alarms of two devices and assert the order, the six fields, the limit, and HTTP 400 for invalid parameters.
- **SDS-ALM-74** (FDS-ALM-07.1) An integration test shall make the read fail and assert HTTP 500 with CORS headers for the allowed origin.
- **SDS-ALM-48** (FDS-ALM-01.1, 01.2, 01.3, 01.4, 01.5, 01.6) Integration test project `tests/Scada.AlarmService.IntegrationTests` [PROPOSED] shall run the schema scripts and `NpgsqlAlarmStoreWriter` against a Testcontainers PostgreSQL.
- **SDS-ALM-49** (FDS-ALM-04.1) Integration tests shall connect as a login granted `alarms_writer` and assert that `UPDATE` and `DELETE` on `alarm_events` and any access to `alarm_state` are denied.
- **SDS-ALM-50** (FDS-ALM-04.2, 04.3, 04.4) Integration tests shall run `PartitionMaintenanceService` with a fake `TimeProvider` and assert which partitions exist after each pass.
- **SDS-ALM-51** (FDS-ALM-02.1, 02.6, 02.3, 02.4) Integration tests shall assert that the projector handles rows in `(tx_id, sequence)` order, holds no state for an alarm without a record, and keeps the latest handled record.
- **SDS-ALM-52** (FDS-ALM-03.1, 03.2, 03.3) An integration test shall stop and start the projector and assert that no record is lost or handled twice.
- **SDS-ALM-53** (FDS-ALM-02.5) An integration test shall hold a transaction open while a later one commits, and assert that the late row is handled exactly once after it commits.
- **SDS-ALM-54** (FDS-ALM-03.4) An integration test shall call `RebuildAsync` and assert that `alarm_state` equals the state derived from all rows.
- **SDS-ALM-55** (FDS-ALM-05.1) A test shall start the AlarmService host and assert that `GET /health/live` returns HTTP 200.
- **SDS-ALM-56** (FDS-ALM-01.7) An integration test shall run a raw `INSERT` into `alarm_events` without `condition_id` and assert that the database refuses it.

## Notes
- **Store order (FDS Terms):** it is the order of `(tx_id, sequence)`. `sequence` alone is unsafe, as concurrent inserts commit in any order (ADR-0004 section 5.3).
- **Gaps:** `ON CONFLICT DO NOTHING` consumes identity values, so permanent gaps in `sequence` are normal and a projector that waits on gaps would stall.
- **Late rows (SDS-ALM-30):** a row is read only when its transaction has finished, so no earlier row can still appear. FDS Q-02, a timeout for gaps, is not needed.
- **Rebuild (SDS-ALM-34):** the FDS leaves a request from outside out of scope (owner decision 2026-12-23), so the design is an internal method that tests call.
- **Test lines:** SDS-ALM-48 to 56, 64 to 66, 68, 73, and 74 are traced by Requirement traits only, with no code comment.
- **Shared role (SDS-ALM-18):** `alarms_writer` exists once per PostgreSQL server, with the same accepted race as `events_writer`.

```csharp
public interface IAlarmStoreWriter
{
    Task WriteAsync(IReadOnlyList<AlarmRecord> records, CancellationToken ct);
}
```

## Open questions
- ~~**Q-01**~~ Resolved in 0.2.0: FDS Q-02 closed as moot with SDS-ALM-30.
- ~~**Q-02**~~ Resolved in 0.2.0: rebuild stays an internal method (FDS out of scope, 2026-12-23).

## Changelog
- 0.4.0 2026-12-26 @ivu — FDS-ALM-07: latest alarms endpoint (69 to 71), CORS for the Production UI (72), tests (73, 74).
- 0.3.1 2026-12-23 @ivu — FDS-ALM-06.3: tie order (67 replaces 61), equal-time test (68).
- 0.3.0 2026-12-23 @ivu — FDS-ALM-06, ADR-0006: kind in alarm_state (57, 58), active alarms endpoint (59 to 63), tests (64 to 66).
- 0.2.0 2026-12-23 @ivu — FDS 0.2.0: SDS-ALM-56 new (01.7, 07 re-cited). 02.2 re-pointed to 02.6 in 15, 16, 31, 51. Reworded to the code: 03, 06, 31, 32, 34, 41. Q-01, Q-02 closed.
- 0.1.0 2026-12-23 @ivu — Initial draft (alarm-state.fds.md 0.1.1, ADR-0004 sections 3 to 5).
