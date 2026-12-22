# ADR-0004: Event store and event-sourced alarms

- **Status:** Accepted
- **Date:** 2026-12-22
- **Decided by:** @ivu
- **Applies to:** device services (first: `Scada.OpcUaDeviceService`), the new EventService and AlarmService, and the later HistorianService.
- **Amends:** [ADR-0002](0002-message-wire-contract.md), amendment 15, which removes amendment 12 (exchange `scada.device-events`).

## Context

Device services report events and alarms (OPC UA events and conditions, FDS-CMP-05, 06). Today the OPC UA device service publishes them as transient `EventMessage`s on `scada.device-events`, and nothing reads them (ADR-0002, amendment 12). Every event is lost.

The system must keep alarms and events for at least 1 year (URS-SYS-15), unchanged (URS-SYS-17), and keep an event record of every event and every alarm change that a device reports (URS-EVT-01 to 03). A transient broker path cannot meet "every event". An event lost while a consumer or the broker is down is gone.

The owner decided that writing events and alarms must not depend on the broker or on another service being up: the device service writes them itself, straight into the databases that keep them.

## Decision

### 1. Services and databases

1. **EventService** owns the event store database and its migrations. Later it also runs the relay of section 6.
2. **AlarmService** owns the alarm database and its migrations. It builds alarm state from the alarm events in its own database (section 5).
3. **HistorianService** owns the history database of tag values. Its design follows in a later ADR.
4. All databases are **PostgreSQL**, one database per service on the same server. Only the history database uses the **TimescaleDB** extension. No service reads another service's tables.
5. **The one exception:** device services write into the event store (section 2) and into the alarm events table (section 4). Both tables are therefore contracts, fixed here. Changing one needs a new ADR.

### 2. The event store

1. One append-only table `events`, range-partitioned by month on `device_time` (PostgreSQL declarative partitioning).
2. Columns:
   - `sequence`: `bigint`, assigned by the database at insert, which gives the order of the store.
   - `device_id`: `uuid`, the device that reported the event.
   - `kind`: `smallint`, `0` for an event reported by the device, `1` for a system event written by the device service (section 4). Values are only appended.
   - `event_id`: `text`, the OPC UA EventId as base64, or a GUID for a system event.
   - `event_type`: `text`, the NodeId of the event type in `nsu=` form. `event_type_name`: `text`, its BrowseName.
   - `device_time`: `timestamptz`, the time the device gave the event.
   - `recorded_time`: `timestamptz`, the time the store received it.
   - `severity`: `smallint`, 1 to 1000.
   - `message`, `source_name`, `condition_id`: `text`, `null` when the device sends none. `condition_id` is set only for a condition.
3. A unique key on `device_id`, `event_id`, and `device_time` prevents duplicates. A writer inserts with "on conflict do nothing", so an event sent again, for example by the condition refresh at each new session, is stored once.
4. Time ranges are queried on `device_time`.
5. EventService creates the partitions ahead of time and drops a partition once all its events are older than the retention of at least 1 year (URS-SYS-15). Backing up older data is the site's task (owner decision 2026-12-22, which lowered the retention from 3 years).

### 3. Writers

1. Device services write through a shared library `Scada.EventStore`, which holds both table contracts and their inserts.
2. Writers connect with a database role per database that may only insert into `events` or `alarm_events`. No writer can change or delete a stored row (URS-SYS-17).
3. Connection details come from service configuration, never from a specification or the repository.
4. Each device keeps one bounded in-memory queue per target table. While a database cannot be written, the device service retries and, when that queue is full, discards the oldest entry with a Warning, as it does for tag values. Queue sizes are set in the device service SDS.
5. The two writes of one alarm change are independent: one can succeed while the other still retries.
6. A device service no longer publishes `EventMessage` on the broker. The exchange `scada.device-events` is removed.

### 4. Alarm events

1. One append-only table `alarm_events` in the alarm database, range-partitioned by month on `device_time`, with the columns and unique key of section 2 plus `active`: `boolean`, whether the alarm is active after this change.
2. A device service writes each condition change of a device to `alarm_events` and to `events`.
3. A device service writes the alarms the system raises itself, a configuration error of a device (URS-DAQ-09) and a configuration change it cannot apply (URS-DAQ-11), as system alarm events (`kind` `1`) to `alarm_events` and to `events`.
4. How the device service reads the active state of a condition, and the event types of system alarms, are set in the device service FDS and SDS.

### 5. Event-sourced alarms

1. AlarmService reads `alarm_events` in `sequence` order and updates the alarm state in its own database.
2. It stores the last `sequence` it handled in the same transaction as the state change.
3. A `sequence` value can become visible after a higher one, because concurrent inserts commit in any order. AlarmService must not skip such a row. How it waits for gaps is set in its SDS.
4. Alarm state can be rebuilt by replaying `alarm_events` from the start.
5. AlarmService creates and drops the partitions of `alarm_events` as EventService does for `events`.
6. Alarm acknowledgement by users is not part of this decision.

### 6. The relay (later)

1. EventService reads new events in `sequence` order and publishes each one as a persistent message to a durable exchange, at least once, with its `sequence` so that a reader can skip one it has already handled.
2. The relay waits for `sequence` gaps as section 5.3 states.
3. Exchange, queue, and message names follow as an amendment of ADR-0002 when the relay is built.

## Alternatives considered

- **Device services publish to the broker and an EventService consumes and stores.** Rejected: events are lost while EventService or the broker is down, unless every queue is made durable and persistent. The owner chose that writing does not depend on the broker.
- **AlarmService fed by the relay from the event store.** Rejected: alarms would wait for the relay to be built and depend on the broker again.
- **AlarmService reads the event store directly.** Rejected: a service would read another service's table.
- **TimescaleDB for events and alarms.** Rejected: event and alarm volumes are far below tag values, and monthly partitions give cheap retention without the Timescale License.

## Consequences

- **Positive:**
  - No event or alarm change from a device is lost once its database has it, and neither database depends on the broker.
  - Alarm state can be rebuilt by replay, and the event store is the record of everything devices reported.
  - The writer roles make stored history unchangeable by design.
- **Negative:**
  - Device services gain two database dependencies, connections, and credentials.
  - An alarm change can be in one database and not yet in the other while one database is down.
  - Entries are lost while a device's queue is full during a long database outage.
  - Two tables are shared contracts. Changing one needs a new ADR and a coordinated release of all writers.
- **Neutral:** the relay and AlarmService are built later. Until then, events and alarm events are stored and not read.

## Follow-up

- Done 2026-12-22: amendment 15 of ADR-0002 removes `scada.device-events` and the `EventMessage` body.
- Write the specifications: event history FDS and SDS (EventService and `Scada.EventStore`), the device service changes (write events and alarm events, condition active state, system alarms, remove the publisher), then an alarm URS, FDS, and SDS (AlarmService).
- The history database and TimescaleDB, including its licence, follow in the historian ADR.
- Verify with a real server whether the condition refresh resends a condition event with its original EventId and Time, which the duplicate key of section 2.3 relies on. See the suggested OPC PLC test server session.
