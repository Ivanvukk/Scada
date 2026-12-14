---
title: Configuration management
level: URS
area: CFG
status: Draft
owner: "@ivu"
version: 0.2.0
last_updated: 2026-12-14
---

# Configuration management — User Requirements

How Process engineers manage the configuration of devices and tags, building on the roles and terms of [system.urs.md](system.urs.md).

## Terms
- **Device configuration, tag configuration:** the settings of one device or one tag, as in URS-DAQ-01 and URS-DAQ-02.
- **Configuration file:** a plain-text table file that a spreadsheet program can open and save, with one row per tag, used for import and export of the tag configuration of one or more devices.
- **Stopped:** a device or tag that the system does not read, while its configuration stays stored (URS-DAQ-03, URS-DAQ-04).

Already covered elsewhere, not repeated here:
- Configure, stop, and show errors for devices and tags: URS-DAQ-01 to URS-DAQ-05, URS-DAQ-09, URS-DAQ-10.
- Recording each configuration change in the audit trail: URS-SYS-19.
- Roles and access rights: URS-SYS-01 to URS-SYS-04.
- Scale of 50 devices and 10,000 tags: URS-SYS-23.

## Requirements

### Bulk configuration
- **URS-CFG-01** The Process engineer shall be able to export the tag configuration of selected devices to a configuration file.
- **URS-CFG-02** The Process engineer shall be able to import tag configurations from a configuration file.
- **URS-CFG-03** If a configuration file contains errors, then the system shall show the Process engineer every error with its position in the file.
- **URS-CFG-04** The system shall accept for import a configuration file that it exported itself.
- **URS-CFG-12** If a configuration file contains an error, then the system shall import none of its rows.
- **URS-CFG-14** When the Process engineer imports a configuration file, the system shall add and update tags without deleting any tag that is missing from the file.
- **URS-CFG-15** The system shall complete the import of a configuration file with 10,000 tags within 60 s.

### Applying changes
- **URS-CFG-05** The system shall apply a change of a device configuration or tag configuration to the reading of values within 10 s after it is saved, without a restart of the system.
- **URS-CFG-06** While a configuration change is applied to one device, the system shall keep reading the other devices without interruption.
- **URS-CFG-07** The Process engineer shall be able to start the reading of a stopped device again.
- **URS-CFG-08** The Process engineer shall be able to start the reading of a stopped tag again.
- **URS-CFG-09** The system shall keep all device configurations and tag configurations across a restart of the system.

### Concurrent changes
- **URS-CFG-10** If a user saves a configuration that another user has changed since the first user opened it, then the system shall reject the save and tell the first user.

### Access
- **URS-CFG-11** The system shall refuse changes of device configurations and tag configurations from users without the Process engineer role.
- **URS-CFG-13** The Maintenance technician, the Administrator, and the Auditor shall be able to view device configurations and tag configurations.

## Out of scope
- Alarm configuration — separate alarm-management URS, later round.
- Historian configuration — later round.
- Backup and restore of configuration — later round.
- Starting and stopping the programs that read devices (containers) — later round, a system-operation need.
- Site procedures for approving or scheduling configuration changes — not a product requirement.
- Import and export of device configurations — this version covers tags only.

## Open questions
- ~~**Q-01**~~ Resolved 2026-12-14: plain-text table format, one row per tag (Terms, URS-CFG-01, 02, 04).
- ~~**Q-02**~~ Resolved 2026-12-14: nothing is imported on error (URS-CFG-12).
- ~~**Q-03**~~ Resolved 2026-12-14: applies as soon as saved, within 10 s (URS-CFG-05).
- ~~**Q-04**~~ Resolved 2026-12-14: only Process engineer changes, three roles view (URS-CFG-11, 13).
- ~~**Q-05**~~ Resolved 2026-12-14: import merges, never deletes (URS-CFG-14).
- ~~**Q-06**~~ Resolved 2026-12-14: 10,000 tags within 60 s (URS-CFG-15).
- ~~**Q-07**~~ Resolved 2026-12-14: tags only (Out of scope).

## Changelog
- 0.2.0 2026-12-14 @ivu — Resolved Q-01 to Q-07: file format Term, URS-CFG-05 measurable, new URS-CFG-12 to URS-CFG-15, device import out of scope.
- 0.1.0 2026-12-14 @ivu — Initial draft: URS-CFG-01 to URS-CFG-11 for device and tag configuration, Q-01 to Q-07 open.
