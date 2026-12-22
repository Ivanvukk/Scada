---
title: System-wide
level: URS
area: SYS
status: Draft
owner: "@ivu"
version: 0.4.0
last_updated: 2026-12-22
---

# System-wide — User Requirements

The roles, shared terms, and quality needs that apply to the whole SCADA system and that every area URS (alarms, data acquisition, …) builds on.

## Terms

### Roles
- **Operator:** watches and runs the process, and needs current values, alarms, alarm acknowledgement, and setpoint writes.
- **Shift supervisor:** oversees the Operators, and needs alarm and event history, alarm overrides, and alarm shelving.
- **Process engineer:** configures what the system monitors, and needs to add devices and tags, set alarm limits, and change historian settings.
- **Maintenance technician:** repairs field devices and their connections, and needs device status, communication status, and diagnostics.
- **Administrator:** runs the system itself, and needs user accounts, permissions, certificates, backups, and updates.
- **Auditor:** has read-only access, and needs history, reports, and the audit trail.
- **User:** a person who works with the system in one or more of the roles above.
- **External system:** an MES, ERP, or other system that exchanges data with the SCADA system.

### Other terms
- **Site:** one plant installation of the system.
- **Device:** a PLC or other field controller that the system reads values from or writes values to.
- **Connection (of a device):** the system's ability to read values from the device. It counts as lost whenever the system cannot read the device, whether the cause lies in the device, the network, or the SCADA system itself.
- **Tag:** one named process signal of a device, for example a tank level.
- **Value:** the reading of one tag at one moment.
- **Raw value:** a value as read from the device, before any averaging or summarizing.
- **Not valid:** shown so that the user can see the displayed value may no longer match the process.
- **Write-permitted role:** Operator, Shift supervisor, or Process engineer, and no other role.
- **History:** stored raw values, alarms, and events.
- **Gap:** a period in history for which the system has no values of a tag.
- **Audit trail:** the stored record of who did what in the system, and when.
- **Configuration change:** a change to devices, tags, alarm limits, historian settings, user accounts, or roles.
- **Outage:** a period in which a server or network part of the SCADA system is unavailable.
- **Planned downtime:** a period, chosen in advance, in which the system is intentionally unavailable, for example for an update.
- **Available:** an Operator can see current values and alarms and can write values to PLCs.
- **Operator client:** one screen session at which a user works with the system.
- **Normal operation:** the process running in its intended state, outside start-up, shutdown, and process upsets.

## Requirements

### Roles and access
- **URS-SYS-01** Each user account shall have one or more roles.
- **URS-SYS-02** The system shall give each user only the access rights of the roles assigned to their user account.
- **URS-SYS-03** Users shall log in with a user account that an Administrator has created in the system.
- **URS-SYS-04** The Administrator shall be able to assign roles to a user account.

### Safety
- **URS-SYS-05** If a device or its connection is lost, then the system shall show each affected value as not valid within 5 s.
- **URS-SYS-06** Users with a write-permitted role shall be able to write values to PLCs.
- **URS-SYS-07** The system shall refuse value writes to PLCs from users without a write-permitted role.
- **URS-SYS-08** The system shall write a value to a PLC only after the user has confirmed the write.

### Data freshness
- **URS-SYS-09** While a device is reachable, the system shall show each of its values no later than 2 s after the value changes in the device.

### Availability and recovery
- **URS-SYS-10** The system shall be available at least 99.5 % of each calendar month, not counting planned downtime.
- ~~**URS-SYS-11** Each planned downtime shall be announced to all users at least the announcement period before it starts.~~ Removed in 0.2.0 — announcing planned downtime is a site procedure, not a product requirement.
- **URS-SYS-12** When the cause of an outage is removed, the system shall meet all requirements of this URS again within 1 min without user action.
- ~~**URS-SYS-13** If an outage lasts at most 1 h, then the system shall store in history every value it read from devices during the outage.~~ Removed in 0.3.0 — during an outage the system cannot read devices either, so there are no values to store; the resulting gap is covered by URS-SYS-16.

### Data retention and integrity
- **URS-SYS-14** The system shall keep raw values in history for at least 1 year.
- **URS-SYS-15** The system shall keep alarms and events in history for at least 1 year.
- **URS-SYS-16** The system shall visibly mark each gap wherever history is shown.
- **URS-SYS-17** The system shall not allow any user to change stored history.

### Security and audit
- **URS-SYS-18** The system shall record each value write to a PLC in the audit trail.
- **URS-SYS-19** The system shall record each configuration change in the audit trail.
- **URS-SYS-20** The system shall record each successful login in the audit trail.
- **URS-SYS-21** The system shall keep audit trail records for at least 3 years.
- **URS-SYS-22** The Auditor shall be able to view the audit trail.
- **URS-SYS-26** The system shall record each failed login attempt in the audit trail.
- **URS-SYS-27** The system shall record each logout in the audit trail.
- **URS-SYS-28** The system shall not allow any user to change audit trail records.

### Scale
- **URS-SYS-23** The system shall meet all requirements of this URS at a site with 50 devices and 10,000 tags that each change once per second.
- **URS-SYS-24** The system shall meet all requirements of this URS while 10 Operator clients are in use at the same time.

### Alarms
- ~~**URS-SYS-25** In normal operation, the system shall present on average at most 6 alarms per hour to each Operator (see Q-04).~~ Removed in 0.2.0 — the alarm rate depends on the site's alarm configuration and is a site performance figure, not a property of the product. Alarm management capabilities go into a separate alarm-management URS.

## Out of scope
- Functional safety — safety functions stay in the PLC or the safety system, and the SCADA system is not a safety system.
- Industry-specific regulations, for example for pharma or power utilities — not required for version 1.
- Redundancy, such as a hot standby server or redundant PLC connections — not in version 1.
- Login with a directory service, such as LDAP — planned for a later version, version 1 uses user accounts kept in the system.
- Remote access from outside the plant network — not required.

## Open questions
None.

## Changelog
- 0.1.0 2026-12-09 @ivu — Initial draft with roles, terms, and system-wide quality needs as decided by the owner.
- 0.2.0 2026-12-09 @ivu — Resolved Q-01 (dropped), Q-02, Q-03, Q-04 (moot), Q-05, and Q-06 as decided by the owner. Removed URS-SYS-11 and URS-SYS-25, and the term "Announcement period", because the product URS covers the SCADA product, not site procedures or site performance. Defined "Write-permitted role", excluded planned downtime from URS-SYS-10, narrowed URS-SYS-20 to successful logins, and added URS-SYS-26 to URS-SYS-28.
- 0.3.0 2026-12-10 @ivu — Removed URS-SYS-13 as decided by the owner, because an outage leaves no device values to store. Kept the term "Outage" (used by URS-SYS-12). Added the term "Connection (of a device)" so that URS-SYS-05 also covers losing the device connection through a fault inside the SCADA system.
- 0.4.0 2026-12-22 @ivu — Owner decision 2026-12-22: URS-SYS-15 retention of alarms and events lowered from 3 years to 1 year. Backing up older history is a site procedure.
