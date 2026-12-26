---
title: Event history
level: FDS
area: EVT
project: Scada.EventService
parents: [URS-EVT-01, URS-EVT-02, URS-EVT-03, URS-EVT-05, URS-SYS-10, URS-SYS-15, URS-SYS-17, URS-MLD-11, URS-JOB-12]
status: Draft
owner: "@ivu"
version: 0.6.0
last_updated: 2026-12-26
---

# Event history — Functional Design

The EventService keeps the event records that device services write into its event store, as decided in [ADR-0004](../../../../docs/adr/0004-event-store-and-event-sourced-alarms.md).

## Terms
Event and Event record have the meaning given in [events.urs.md](../../../../docs/requirements/events.urs.md). Alarm change has the meaning given in [alarms.urs.md](../../../../docs/requirements/alarms.urs.md).

- **Event store:** the database of the EventService in which device services keep event records.
- **Writer:** a device service that writes event records into the Event store.
- **Event-type-specific field:** a field that an event type adds beyond the fields every event has.
- **Kind:** whether an event record holds an event reported by a device or an event that a Writer raised itself.

## Requirements

### FDS-EVT-01 Keeping event records · from URS-EVT-01, URS-EVT-02, URS-EVT-03
- **FDS-EVT-01.1** The EventService shall keep each event record that a Writer writes into the Event store.
- ~~**FDS-EVT-01.2** The EventService shall keep each event record with its device, Kind, event id, event type, device time, severity, message, source name, and condition id.~~ Replaced by FDS-EVT-01.7 (owner decision 2026-12-23, ADR-0005).
- **FDS-EVT-01.3** The EventService shall keep with each event record the time at which the Event store received it.
- **FDS-EVT-01.4** If a Writer writes an event record whose device, event id, and device time equal those of a kept event record, then the EventService shall keep only the first.
- **FDS-EVT-01.5** The EventService shall keep the event records of a device in the order in which a Writer writes them.
- **FDS-EVT-01.6** The EventService shall keep an event record whose device has no Device configuration.
- **FDS-EVT-01.7** The EventService shall keep each event record with its device, Kind, event id, event type, device time, severity, message, source name, condition id, and whether it holds an alarm change.
- **FDS-EVT-01.8** The EventService shall keep the Event-type-specific fields of each event record that a Writer supplies, with none for an event record without them.

### FDS-EVT-02 Protection and retention · from URS-SYS-15, URS-SYS-17
- **FDS-EVT-02.1** The EventService shall allow a Writer only to add event records, never to change or remove one.
- ~~**FDS-EVT-02.2** The EventService shall keep each event record for at least 3 years after its device time.~~ Replaced by FDS-EVT-02.5 (owner decision 2026-12-22, URS-SYS-15 lowered to 1 year).
- ~~**FDS-EVT-02.3** The EventService shall remove an event record at the latest 31 days after it becomes older than 3 years.~~ Replaced by FDS-EVT-02.6 (owner decision 2026-12-22).
- **FDS-EVT-02.4** The EventService shall prepare the Event store so that Writers can add event records for at least 1 month while the EventService is not running.
- **FDS-EVT-02.5** The EventService shall keep each event record for at least 1 year after its device time.
- **FDS-EVT-02.6** The EventService shall remove an event record at the latest 35 days after it becomes older than 1 year.

### FDS-EVT-03 Health · from URS-SYS-10
- **FDS-EVT-03.1** The EventService shall report live on a health check endpoint while it runs.

### FDS-EVT-04 Latest event records · from URS-EVT-05, URS-MLD-11, URS-JOB-12
- **FDS-EVT-04.1** When asked for the latest event records, the EventService shall return the 100 event records of all devices with the latest device time, latest first.
- ~~**FDS-EVT-04.2** The EventService shall return each such record with its device, device time, severity, event type name, message, and whether it holds an alarm change.~~ Replaced by FDS-EVT-04.7 (owner request 2026-12-26).
- **FDS-EVT-04.3** The EventService shall order event records with equal device time by the order in which the Event store received them, the latest received first.
- **FDS-EVT-04.4** Where a request names a device, the EventService shall return only event records of that device.
- **FDS-EVT-04.5** Where a request names an event type, the EventService shall return only event records with that event type name.
- **FDS-EVT-04.6** Where a request names a number from 1 to 100, the EventService shall return at most that many event records.
- **FDS-EVT-04.7** The EventService shall return each such record with its device, device time, severity, event type name, message, event id, and whether it holds an alarm change.

## Out of scope
- Backing up event records before they are removed — a site procedure (owner decision 2026-12-22).
- Viewing event records for a time range (URS-EVT-04) — later step (URS Q-01).
- Publishing event records to other services through the relay — later (ADR-0004, section 6).
- Deriving alarm state — the AlarmService ([alarm-state.fds.md](../../../Scada.AlarmService/docs/specs/alarm-state.fds.md)).
- Writing event records from a device — the device service, [companion-interfaces.fds.md](../../../Scada.OpcUaDeviceService/docs/specs/companion-interfaces.fds.md) groups FDS-CMP-05 and 06.

- Reading Event-type-specific fields through the read endpoint and showing them in the UI — out of scope for now, owner decision 2026-12-23 (ADR-0007).

## Open questions
- ~~**Q-01**~~ Resolved in 0.1.1: Writers can add event records for at least 1 month while the EventService is not running (02.4, owner decision 2026-12-22).

## Changelog
- 0.6.0 2026-12-26 @ivu — Owner request 2026-12-26: latest event records of one device, one event type, and a number (04.4 to 04.6), event id returned (04.7 replaces 04.2).
- 0.5.0 2026-12-23 @ivu — Owner decision 2026-12-23 (ADR-0007): event record keeps Event-type-specific fields (01.8), reading them out of scope.
- 0.4.1 2026-12-23 @ivu — Owner decision 2026-12-23: tie order for equal device time (04.3).
- 0.4.0 2026-12-23 @ivu — Owner decisions 2026-12-23 (ADR-0006): latest event records of all devices (group 04), out-of-scope lines updated.
- 0.3.0 2026-12-23 @ivu — Owner decision 2026-12-23 (ADR-0005): event record also holds whether it is an alarm change (01.7 replaces 01.2).
- 0.2.0 2026-12-22 @ivu — Owner decisions 2026-12-22: retention 1 year (02.5 replaces 02.2), removal within 35 days (02.6 replaces 02.3), liveness endpoint (group 03), backup out of scope.
- 0.1.1 2026-12-22 @ivu — Owner decision 2026-12-22: Q-01 resolved, storage prepared 1 month ahead (02.4).
- 0.1.0 2026-12-22 @ivu — Initial draft (owner decisions 2026-12-22, ADR-0004).
