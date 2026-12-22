---
title: Event history
level: URS
area: EVT
status: Draft
owner: "@ivu"
version: 0.1.1
last_updated: 2026-12-22
---

# Event history — User Requirements

What Shift supervisors and Auditors need from the record of events that devices report, building on the roles and terms of [system.urs.md](system.urs.md).

## Terms
- **Event:** a notification that a device reports about something that happened on it, for example a mould change or an alarm becoming active.
- **Event record:** the stored copy of one event.

## Requirements

### Recording events
- **URS-EVT-01** The system shall keep an event record of every event that a device reports.
- **URS-EVT-02** The system shall keep each event record with its device, the time the device gave the event, its event type, its severity, and its message.
- **URS-EVT-03** The system shall keep an event record of each change of an alarm that a device reports.

### Viewing events
- **URS-EVT-04** The Shift supervisor and the Auditor shall be able to view the event records of a device for a chosen time range.

## Out of scope
- Alarm state, alarm acknowledgement, and alarm shelving — a separate alarm area.
- Events that the system itself causes, such as configuration changes — the audit trail of [system.urs.md](system.urs.md).
- Fields specific to one event type — later, with the event types that need them.
- Reports and export of event records — later.
- Retention and protection of event records — covered by URS-SYS-15 and URS-SYS-17.

## Open questions
- ~~**Q-01**~~ Resolved 2026-12-22 by @ivu: recording comes first, viewing (URS-EVT-04) in a later step.

## Changelog
- 0.1.1 2026-12-22 @ivu — Q-01 resolved: recording first, viewing later.
- 0.1.0 2026-12-22 @ivu — Initial draft (owner decision 2026-12-22: a new service records device events).
