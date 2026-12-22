---
title: Data acquisition
level: URS
area: DAQ
status: In Review
owner: "@ivu"
version: 0.6.0
last_updated: 2026-12-22
---

# Data acquisition — User Requirements

What Process engineers, Maintenance technicians, and Administrators need to set up, check, and diagnose the reading of values from devices, building on the roles and terms of [system.urs.md](system.urs.md).

## Terms
- **Device configuration:** the settings a Process engineer enters so that the system can read values from one device.
- **Tag configuration:** the settings a Process engineer enters so that the system can read one tag.
- **Configuration error:** a part of a device configuration or tag configuration that the system cannot use to read values.
- **Engineering unit:** the unit of measure in which users read a tag value, for example m, °C, or bar.
- **EUROMAP 77:** the OPC UA interface for data exchange between injection moulding machines and an MES, also published as OPC 40077.
- **Machine description:** what a machine with a EUROMAP 77 interface reports about itself: its interfaces, their identification, the components present, and the features it supports.
- **Diagnostic figures:** per device, the connection state, the number of values read per second, the delay from reading a value to passing it on, and the number of errors.

## Requirements

### Devices and tags
- **URS-DAQ-01** The Process engineer shall be able to configure each device that the system reads values from.
- **URS-DAQ-02** The Process engineer shall be able to configure each tag that the system reads from a device.
- **URS-DAQ-03** The Process engineer shall be able to stop the system reading a device without deleting its device configuration.
- **URS-DAQ-04** The Process engineer shall be able to stop the system reading a tag without deleting its tag configuration.
- **URS-DAQ-05** If a device configuration or tag configuration contains configuration errors, then the system shall show the Process engineer every configuration error found.
- **URS-DAQ-09** If a device configuration contains a configuration error, then the system shall raise an alarm that names the device.
- **URS-DAQ-10** The Process engineer shall be able to open, from a device configuration, the latest log entries of that device, filtered to that device.
- **URS-DAQ-11** If the system cannot apply a saved configuration change to the reading of a device, then the system shall raise an alarm that names the device.
- **URS-DAQ-12** The Process engineer shall be able to connect an injection moulding machine that offers a EUROMAP 77 interface.
- **URS-DAQ-13** The system shall keep the latest Machine description of each device that has a EUROMAP 77 interface.
- ~~**URS-DAQ-14** The Process engineer shall be able to request a new Machine description of a device.~~ Withdrawn (owner decision 2026-12-22: the Machine description is always read automatically).
- ~~**URS-DAQ-15** The Process engineer shall be able to turn off, per device, the automatic reading of the Machine description.~~ Withdrawn (owner decision 2026-12-22: the Machine description is always read automatically).
- **URS-DAQ-16** The Process engineer shall be able to view the latest Machine description of a device with the time it was reported.
- **URS-DAQ-17** The Process engineer shall be able to create tags for a machine from its Machine description without typing their addresses.

### Engineering units
- **URS-DAQ-06** The Process engineer shall be able to configure, for each tag, how the system converts the value read from the device into engineering units.
- **URS-DAQ-07** If a value read from a device cannot be converted as configured for its tag, then the system shall show that value as not valid.

### Diagnostics
- **URS-DAQ-08** The Administrator and the Maintenance technician shall be able to collect the diagnostic figures of every device in the site's own monitoring tools.

## Out of scope
- Data freshness, values shown as not valid after a connection loss, and scale — covered by [system.urs.md](system.urs.md) (URS-SYS-05, URS-SYS-09, URS-SYS-23).
- Recording configuration changes — covered by URS-SYS-19.
- Which roles receive which alarms — left to a later alarm URS. Until then every role receives every alarm.
- How and where log entries and diagnostic figures are displayed — left for later.
- Timing records of single operations — only summary figures are needed.

## Open questions
- ~~**Q-01**~~ Resolved 2026-12-14: a configuration error raises an alarm (URS-DAQ-09) and the Process engineer opens the device's latest log entries (URS-DAQ-10).
- ~~**Q-02**~~ Resolved 2026-12-14: the Administrator and the Maintenance technician need the diagnostic figures (URS-DAQ-08), only as summary figures, with no custom display in the product.

## Changelog
- 0.5.0 2026-12-22 @ivu — Owner decision 2026-12-22: Machine description kept (URS-DAQ-13), requested by the Process engineer (URS-DAQ-14), automatic reading can be turned off per device (URS-DAQ-15), viewed with its report time (URS-DAQ-16), tags created from it (URS-DAQ-17).
- 0.4.0 2026-12-16 @ivu — Owner decision 2026-12-16: injection moulding machines with a EUROMAP 77 interface (URS-DAQ-12).
- 0.2.0 2026-12-14 @ivu — Resolved Q-01 and Q-02 as decided by the owner: added URS-DAQ-09 and URS-DAQ-10, widened URS-DAQ-08 to the Maintenance technician, extended Out of scope.
- 0.3.0 2026-12-14 @ivu — Added URS-DAQ-11 as decided by the owner: an alarm when a configuration change cannot be applied to a device.
- 0.1.0 2026-12-10 @ivu — Initial draft (drafted by urs-writer) of the minimal needs that parent the OPC UA device FDS groups 01, 02, 14, and 21, as decided by the owner on FDS Q-01.
