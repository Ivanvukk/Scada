---
title: Machine description
level: FDS
area: MD
project: Scada.ManagementService
parents: [URS-DAQ-13]
status: Draft
owner: "@ivu"
version: 0.3.0
last_updated: 2026-12-22
---

# Machine description — Functional Design

ManagementService keeps the latest Machine description that a device service reports for a device with a EUROMAP 77 interface, and asks a device service for a new one when the Process engineer requests it.

## Terms

Machine description has the meaning given in [data-acquisition.urs.md](../../../../docs/requirements/data-acquisition.urs.md). Discovery result message, Interface, and Interface profile have the meaning given in [companion-interfaces.fds.md](../../../Scada.OpcUaDeviceService/docs/specs/companion-interfaces.fds.md). Configuration interface and Device configuration have the meaning given in [device-configuration.fds.md](device-configuration.fds.md).

- **Report time:** the time at which the device service completed the discovery, as given in the Discovery result message.

## Requirements

### FDS-MD-01 Keep the Machine description · from URS-DAQ-13
- **FDS-MD-01.1** When the ManagementService receives a Discovery result message, the ManagementService shall store its content as the Machine description of the device it names.
- **FDS-MD-01.2** When the ManagementService receives a Discovery result message for a device that has a Machine description, the ManagementService shall replace that Machine description.
- **FDS-MD-01.3** The ManagementService shall keep the Report time with each Machine description.
- **FDS-MD-01.4** The ManagementService shall return the latest Machine description of a device and its Report time through the configuration interface.
- **FDS-MD-01.5** If a Discovery result message names a device that has no Device configuration, then the ManagementService shall log an entry at severity Warning and store nothing.
- **FDS-MD-01.6** If a Discovery result message cannot be read, then the ManagementService shall log an entry at severity Error and store nothing.
- **FDS-MD-01.7** The ManagementService shall keep each Machine description across a restart of the ManagementService.
- **FDS-MD-01.8** When a Device configuration is deleted, the ManagementService shall delete the Machine description of that device.
- **FDS-MD-01.9** The ManagementService shall keep the Machine description of a device that is disabled, has lost its connection, or has the Interface profile None.
- **FDS-MD-01.10** If a device has no Machine description, then the ManagementService shall report through the configuration interface that none exists.
- **FDS-MD-01.11** If storing a Machine description fails, then the ManagementService shall log an entry at severity Error and keep the previous Machine description.

### FDS-MD-02 Request a Machine description · from URS-DAQ-14
- ~~**FDS-MD-02.1** When the Process engineer requests a new Machine description of a device through the configuration interface, the ManagementService shall send a Discover command to the device service of that device.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**FDS-MD-02.2** If the ManagementService cannot send a Discover command, then the ManagementService shall report through the configuration interface that the request failed.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).

### FDS-MD-03 Message broker unavailable · from URS-DAQ-13
- **FDS-MD-03.1** While the message broker is unavailable, the ManagementService shall keep serving the configuration interface and retry connecting to the message broker.

## Out of scope
- Showing the Machine description in the configuration UI, and requesting it from there — next step, owner decision 2026-12-22.
- Creating tags from the Machine description — later step, owner decision 2026-12-22.
- Discovery result messages lost while the message broker or ManagementService is unavailable — accepted risk, the Machine description stays until the next discovery (owner decision 2026-12-22).
- Ordering of Discovery result messages, results for devices that are not OPC UA devices, and more than one ManagementService instance — not needed, owner decision 2026-12-22.

## Open questions

None.

## Changelog
- 0.1.0 2026-12-22 @ivu — Initial draft from owner decisions 2026-12-22: sunshine scenario 01.1 to 01.4, failure handling 01.5 to 01.9, request 02.1.
- 0.2.0 2026-12-22 @ivu — Owner decisions on SDS questions: 01.10, 01.11, 02.2, broker unavailable 03.1, lost Discover commands accepted.
- 0.3.0 2026-12-22 @ivu — Owner decision 2026-12-22: discovery is always automatic, 02.1 and 02.2 withdrawn.
