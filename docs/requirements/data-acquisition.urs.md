---
title: Data acquisition
level: URS
area: DAQ
status: Draft
owner: "@ivu"
version: 0.1.0
last_updated: 2026-12-10
---

# Data acquisition — User Requirements

What Process engineers, Maintenance technicians, and Administrators need to set up, check, and diagnose the reading of values from devices, building on the roles and terms of [system.urs.md](system.urs.md).

## Terms
- **Device configuration:** the settings a Process engineer enters so that the system can read values from one device.
- **Tag configuration:** the settings a Process engineer enters so that the system can read one tag.
- **Configuration error:** a part of a device configuration or tag configuration that the system cannot use to read values.
- **Engineering unit:** the unit of measure in which users read a tag value, for example m, °C, or bar.
- **Diagnostic figures:** per device, the connection state, the number of values read per second, the delay from reading a value to passing it on, and the number of errors.

## Requirements

### Devices and tags
- **URS-DAQ-01** The Process engineer shall be able to configure each device that the system reads values from.
- **URS-DAQ-02** The Process engineer shall be able to configure each tag that the system reads from a device.
- **URS-DAQ-03** The Process engineer shall be able to stop the system reading a device without deleting its device configuration.
- **URS-DAQ-04** The Process engineer shall be able to stop the system reading a tag without deleting its tag configuration.
- **URS-DAQ-05** If a device configuration or tag configuration contains configuration errors, then the system shall show the Process engineer every configuration error found (see Q-01).

### Engineering units
- **URS-DAQ-06** The Process engineer shall be able to configure, for each tag, how the system converts the value read from the device into engineering units.
- **URS-DAQ-07** If a value read from a device cannot be converted as configured for its tag, then the system shall show that value as not valid.

### Diagnostics
- **URS-DAQ-08** The Administrator shall be able to collect the diagnostic figures of every device in the site's own monitoring tools (see Q-02).

## Out of scope
- Data freshness, values shown as not valid after a connection loss, and scale — covered by [system.urs.md](system.urs.md) (URS-SYS-05, URS-SYS-09, URS-SYS-23).
- Recording configuration changes — covered by URS-SYS-19.

## Open questions
- **Q-01** @ivu — Where does the Process engineer see configuration errors (URS-DAQ-05)? Default: with the status of the affected device, listing every error, not only in a log file.
- **Q-02** @ivu — Which role needs the diagnostic figures, and do they include timing records of single operations, such as one write? Default: the Administrator, only the figures listed in Terms, and no records of single operations.

## Changelog
- 0.1.0 2026-12-10 @ivu — Initial draft (drafted by urs-writer) of the minimal needs that parent the OPC UA device FDS groups 01, 02, 14, and 21, as decided by the owner on FDS Q-01.
