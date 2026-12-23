---
title: Alarms
level: URS
area: ALM
status: Draft
owner: "@ivu"
version: 0.2.0
last_updated: 2026-12-23
---

# Alarms — User Requirements

What Operators and Shift supervisors need from the record and the current state of alarms, building on the roles and terms of [system.urs.md](system.urs.md).

## Terms
- **Alarm:** a condition on a device that is either active or inactive, identified by its device and the alarm the device reports, or for a System alarm by its device and its cause.
- **Alarm change:** an alarm becoming active or becoming inactive.
- **Active alarm:** an alarm whose latest alarm change is becoming active.
- **System alarm:** an alarm that the system raises itself, as in URS-DAQ-09 and URS-DAQ-11.
- **Alarm change record:** the stored copy of one alarm change.

## Requirements

### Recording alarms
- **URS-ALM-01** The system shall keep an alarm change record of every alarm change that a device reports.
- **URS-ALM-02** The system shall keep each alarm change record with its device, alarm, time, severity, and message text, and whether the alarm became active or inactive.
- **URS-ALM-03** The system shall keep an alarm change record of every system alarm that it raises.
- **URS-ALM-09** When the cause of a System alarm is gone, the system shall record that the System alarm became inactive.
- **URS-ALM-04** When any part of the system is restarted, the system shall not lose any alarm change.

### Alarm state
- **URS-ALM-05** The system shall keep the current state of each alarm, so that the active alarms of a device are known at any time.

### Viewing alarms
- **URS-ALM-06** The Operator shall be able to view the active alarms of a device.
- **URS-ALM-08** The Operator shall be able to view the active alarms of all devices together.
- **URS-ALM-07** The Shift supervisor shall be able to view the alarm change records of a device for a chosen time range.

## Out of scope
- Alarm acknowledgement, alarm shelving, and alarm overrides — later alarm-management step.
- Configuration of alarm limits — later alarm-management step.
- Notifying users of alarms — later.
- Which roles receive which alarms — see Out of scope of [data-acquisition.urs.md](data-acquisition.urs.md).
- Alarm rates and alarm philosophy — site matters, not product requirements.
- Retention and protection of alarm change records — covered by URS-SYS-15 and URS-SYS-17.
- Event records of alarm changes — URS-EVT-03.
- Marking the alarms of a disconnected device as unknown — later viewing step, the last known state is kept (Q-04).
- An alarm priority set in the product — later alarm-management step. The severity the device reports is kept (Q-02).

## Open questions
- ~~**Q-01**~~ Resolved 2026-12-22 by @ivu: recording and state first, viewing (URS-ALM-06, 07, 08) in a later step.
- ~~**Q-02**~~ Resolved 2026-12-23 by @ivu: the severity the device reports is kept (URS-ALM-02), a product priority later.
- ~~**Q-03**~~ Resolved 2026-12-23 by @ivu: device plus the alarm the device reports, a System alarm by device plus cause (term Alarm).
- ~~**Q-04**~~ Resolved 2026-12-23 by @ivu: the last known state is kept without a marker in this round.
- ~~**Q-05**~~ Resolved 2026-12-23 by @ivu: a System alarm becomes inactive when its cause is gone (URS-ALM-09).
- ~~**Q-06**~~ Resolved 2026-12-23 by @ivu: the message text the device reports is kept (URS-ALM-02).

## Changelog
- 0.1.0 2026-12-22 @ivu — Initial draft (owner decision 2026-12-22: store only, viewing later).
- 0.2.0 2026-12-23 @ivu — Owner decisions: Q-02 to Q-06 resolved, severity and message text kept (ALM-02), System alarm becomes inactive (ALM-09), all devices view (ALM-08), alarm identity in Terms.
