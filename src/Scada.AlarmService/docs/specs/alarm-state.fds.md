---
title: Alarm state
level: FDS
area: ALM
project: Scada.AlarmService
parents: [URS-ALM-01, URS-ALM-02, URS-ALM-03, URS-ALM-04, URS-ALM-05, URS-ALM-08, URS-ALM-09, URS-SYS-10, URS-SYS-15, URS-SYS-17, URS-ALM-06, URS-MLD-12]
status: Draft
owner: "@ivu"
version: 0.4.0
last_updated: 2026-12-26
---

# Alarm state — Functional Design

The AlarmService keeps the alarm change records that device services write into its alarm store and derives from them the current state of each alarm, as decided in [ADR-0004](../../../../docs/adr/0004-event-store-and-event-sourced-alarms.md).

## Terms
Alarm, Alarm change, Active alarm, System alarm, and Alarm change record have the meaning given in [alarms.urs.md](../../../../docs/requirements/alarms.urs.md).

- **Alarm store:** the database of the AlarmService in which device services keep alarm change records.
- **Writer:** a device service that writes alarm change records into the Alarm store.
- **Kind:** whether an alarm change record holds an alarm reported by a device (device alarm) or a System alarm.
- **Alarm state:** for one alarm, whether it is active or inactive, together with its latest alarm change record.
- **Change id:** the identifier that a Writer gives one alarm change, for example the event id a device reports.
- **Store order:** the order in which the Alarm store accepted the alarm change records.
- **Handled record:** an alarm change record that the AlarmService has used to update the Alarm state.

## Requirements

### FDS-ALM-01 Keeping alarm change records · from URS-ALM-01, URS-ALM-02, URS-ALM-03, URS-ALM-09
- **FDS-ALM-01.1** The AlarmService shall keep each alarm change record that a Writer writes into the Alarm store.
- **FDS-ALM-01.2** The AlarmService shall keep each alarm change record with its device, Kind, alarm, Change id, device time, severity, message text, and whether the alarm became active or inactive.
- **FDS-ALM-01.3** The AlarmService shall keep with each alarm change record the time at which the Alarm store received it.
- **FDS-ALM-01.4** If a Writer writes an alarm change record whose device, Change id, and device time equal those of a kept alarm change record, then the AlarmService shall keep only the first.
- **FDS-ALM-01.5** The AlarmService shall keep the alarm change records of a device in the order in which a Writer writes them.
- **FDS-ALM-01.6** The AlarmService shall keep an alarm change record whose device has no Device configuration.
- **FDS-ALM-01.7** If a Writer writes an alarm change record without its alarm, then the AlarmService shall refuse it.

### FDS-ALM-02 Alarm state · from URS-ALM-05
- **FDS-ALM-02.1** The AlarmService shall keep the Alarm state of each alarm that has an alarm change record.
- ~~**FDS-ALM-02.2** The AlarmService shall derive the Alarm state of an alarm from its latest alarm change record only.~~ Replaced by FDS-ALM-02.6 (owner decision 2026-12-23, Q-01).
- **FDS-ALM-02.3** While an alarm has no alarm change record, the AlarmService shall hold no Alarm state for it.
- **FDS-ALM-02.4** The AlarmService shall handle each alarm change record exactly once, in Store order.
- **FDS-ALM-02.5** When an alarm change record becomes visible in the Alarm store after later records, the AlarmService shall handle it exactly once.
- **FDS-ALM-02.6** The AlarmService shall derive the Alarm state of an alarm from its alarm change record that is last in Store order.

### FDS-ALM-03 Restart and rebuild · from URS-ALM-04, URS-ALM-05
- **FDS-ALM-03.1** When the AlarmService restarts, it shall continue with the first record after the last Handled record.
- **FDS-ALM-03.2** When the AlarmService restarts, it shall not lose the change of any alarm change record.
- **FDS-ALM-03.3** When the AlarmService restarts, it shall not handle a Handled record again.
- **FDS-ALM-03.4** When a rebuild is requested, the AlarmService shall rebuild the Alarm state of every alarm from all kept alarm change records.

### FDS-ALM-04 Protection and retention · from URS-SYS-15, URS-SYS-17
- **FDS-ALM-04.1** The AlarmService shall allow a Writer only to add alarm change records, never to change or remove one.
- **FDS-ALM-04.2** The AlarmService shall keep each alarm change record for at least 1 year after its device time.
- **FDS-ALM-04.3** The AlarmService shall remove an alarm change record at the latest 35 days after it becomes older than 1 year.
- **FDS-ALM-04.4** The AlarmService shall prepare the Alarm store so that Writers can add alarm change records for at least 1 month while the AlarmService is not running.

### FDS-ALM-05 Health · from URS-SYS-10
- **FDS-ALM-05.1** The AlarmService shall report live on a health check endpoint while it runs.

### FDS-ALM-06 Active alarms · from URS-ALM-08
- **FDS-ALM-06.1** When asked for the active alarms, the AlarmService shall return up to 100 active alarms of all devices, latest change first by the device time of their latest alarm change record.
- **FDS-ALM-06.2** The AlarmService shall return each such alarm with its device, Kind, severity, message text, and the device time of its latest alarm change record.
- **FDS-ALM-06.3** The AlarmService shall order active alarms with equal device time by Store order of their latest alarm change record, the latest first.

### FDS-ALM-07 Latest alarms of a device · from URS-MLD-12, URS-ALM-06
- **FDS-ALM-07.1** When asked for the latest alarms of a device, the AlarmService shall return its alarms, active and inactive, latest change first by the device time of their latest alarm change record.
- **FDS-ALM-07.2** The AlarmService shall return each such alarm with its device, alarm, severity, message text, whether it is active, and the device time of its latest alarm change record.
- **FDS-ALM-07.3** The AlarmService shall order alarms with equal device time by Store order of their latest alarm change record, the latest first.
- **FDS-ALM-07.4** The AlarmService shall return at most 100 alarms, or fewer where the request names a number from 1 to 100.

## Out of scope
- Backing up alarm change records before they are removed — a site procedure (same decision as the Event store).
- Viewing the alarm change records of a device for a time range (URS-ALM-07) — later step (URS Q-01).
- Alarm acknowledgement, shelving, overrides, priorities, and notification — later alarm-management step.
- Writing alarm change records from a device and raising System alarms — the device services, [companion-interfaces.fds.md](../../../Scada.OpcUaDeviceService/docs/specs/companion-interfaces.fds.md) and [opc-ua-device.fds.md](../../../Scada.OpcUaDeviceService/docs/specs/opc-ua-device.fds.md).
- Publishing alarm change records to other services through the relay — later (ADR-0004, section 6).
- Requesting a rebuild from outside the AlarmService — the rebuild stays internal (owner decision 2026-12-23).

## Open questions
- ~~**Q-01**~~ Resolved in 0.2.0: the record handled last, in Store order, decides the Alarm state (02.6, owner decision 2026-12-23).
- ~~**Q-02**~~ Closed in 0.2.0: moot, the AlarmService does not time out gaps, 02.5 handles a late record exactly once (owner decision 2026-12-23).

## Changelog
- 0.4.0 2026-12-26 @ivu — Owner request 2026-12-26: latest alarms of one device (new group 07).
- 0.3.1 2026-12-23 @ivu — Owner decision 2026-12-23: tie order of active alarms (06.3).
- 0.3.0 2026-12-23 @ivu — Owner decisions 2026-12-23 (ADR-0006): active alarms of all devices (group 06), viewing out-of-scope line narrowed.
- 0.2.0 2026-12-23 @ivu — Owner decisions 2026-12-23: last in Store order decides (02.6 replaces 02.2), alarm required (01.7), rebuild request out of scope, Q-01 and Q-02 closed.
- 0.1.1 2026-12-23 @ivu — Duplicates identified by device, Change id, and device time as in ADR-0004 section 2.3 (01.2, 01.4), so an active and an inactive change at the same time are both kept.
- 0.1.0 2026-12-23 @ivu — Initial draft (ADR-0004, alarms.urs.md 0.2.0, decisions mirrored from event-history.fds.md 0.2.0).
