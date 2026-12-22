---
title: Device configuration
level: FDS
area: CFG
project: Scada.ManagementService
parents: [URS-DAQ-01, URS-DAQ-02, URS-DAQ-03, URS-DAQ-04, URS-DAQ-05, URS-CFG-09, URS-SYS-23]
status: Draft
owner: "@ivu"
version: 0.9.0
last_updated: 2026-12-21
---

# Device configuration — Functional Design

ManagementService owns all device and tag configuration: it creates, reads, updates, deletes, and keeps it across a restart, and serves it to the device services (see [Services.md](../../../../.doc/Services.md)).

## Terms

Device, Tag, Settings, Tag address, Scan rate, Deadband, Raw and scaled ranges, Reconnect period, Authentication mode, Credential reference, and ManagementService have the meaning given in [opc-ua-device.fds.md](../../Scada.OpcUaDeviceService/docs/specs/opc-ua-device.fds.md).

- **Device configuration:** the stored name, description, device type, enabled flag, Reconnect period, Authentication mode, Credential reference, and Settings of one Device.
- **Tag configuration:** the stored name, description, type, data access, data type, enabled flag, device, Tag address, engineering unit, Raw and scaled ranges, decimal places, Scan rate, and Deadband of one Tag. Runtime values (current value, previous value, quality, value timestamp) are not part of it.
- **Enabled flag:** the stored flag that says whether the system shall read the Device or the Tag. It is the only way reading is stopped in this feature.
- **Configuration interface** [PROPOSED]**:** the HTTPS interface with JSON content of ManagementService through which a client creates, reads, updates, and deletes configurations. Its paths are proposed in the SDS.
- **Configuration endpoint:** `GET /api/devices/{deviceId}/configuration` over HTTPS, as defined in [ADR-0002](../../../../docs/adr/0002-message-wire-contract.md) section 5.
- **Configuration document:** the JSON document that the configuration endpoint returns.
- **Default value:** the value a new device or tag has in the shared domain model when an item is not given (owner decision 2026-12-16), listed per item in the SDS.
- **Valid configuration:** a device configuration or tag configuration without configuration errors.

## Requirements

### FDS-CFG-01 Device configuration · from URS-DAQ-01
- **FDS-CFG-01.1** When a client creates a device configuration with valid configuration, the ManagementService shall store it and return the identifier of the new device.
- **FDS-CFG-01.2** When a client reads one device configuration, the ManagementService shall return all its stored items.
- **FDS-CFG-01.3** When a client lists device configurations, the ManagementService shall return every stored device configuration.
- **FDS-CFG-01.4** When a client updates a device configuration with valid configuration, the ManagementService shall store the new values.
- **FDS-CFG-01.5** When a client deletes a device configuration, the ManagementService shall no longer return that device configuration in reads or lists and no longer count its name for name uniqueness.
- **FDS-CFG-01.6** If a client reads, updates, or deletes a device that does not exist, then the ManagementService shall report that the device does not exist.
- **FDS-CFG-01.7** When the ManagementService creates a device configuration, it shall assign an identifier that never changes.
- **FDS-CFG-01.8** When a client updates a device configuration with valid configuration, the ManagementService shall replace the whole stored device configuration with the request.
- **FDS-CFG-01.9** When a device configuration update leaves out an item, the ManagementService shall store the default value for that item.
- **FDS-CFG-02.11** When a client lists tag configurations, the ManagementService shall include the tag configurations whose device was deleted.

### FDS-CFG-02 Tag configuration · from URS-DAQ-02
- **FDS-CFG-02.1** When a client creates a tag configuration for an existing device with valid configuration, the ManagementService shall store it and return the identifier of the new tag.
- **FDS-CFG-02.2** When a client reads one tag configuration, the ManagementService shall return all its stored items.
- **FDS-CFG-02.3** When a client lists the tag configurations of a device, the ManagementService shall return every stored tag configuration of that device.
- **FDS-CFG-02.4** When a client updates a tag configuration with valid configuration, the ManagementService shall store the new values.
- **FDS-CFG-02.5** When a client deletes a tag configuration, the ManagementService shall remove it from storage.
- **FDS-CFG-02.6** If a client creates a tag configuration for a device that does not exist, then the ManagementService shall report that the device does not exist and store nothing.
- **FDS-CFG-02.7** If a client reads, updates, or deletes a tag that does not exist, then the ManagementService shall report that the tag does not exist.
- ~~**FDS-CFG-02.8** When a device configuration is deleted, the ManagementService shall also delete the tag configurations of that device.~~ Struck: owner keeps the tags (Q-02).
- **FDS-CFG-02.9** When a device configuration is deleted, the ManagementService shall keep the tag configurations of that device unchanged.
- **FDS-CFG-02.10** When the ManagementService creates a tag configuration, it shall assign an identifier that never changes.
- **FDS-CFG-02.12** When a client updates a tag configuration with valid configuration, the ManagementService shall replace the whole stored tag configuration with the request.
- **FDS-CFG-02.13** When a tag configuration update leaves out an item, the ManagementService shall store the default value for that item.
- **FDS-CFG-02.14** If a client lists the tag configurations of a deleted device by that device, then the ManagementService shall report that the device does not exist.
- **FDS-CFG-02.15** Where a client updates a tag configuration, the ManagementService shall allow the update to assign the tag to another device.
- **FDS-CFG-02.16** If a tag configuration update assigns the tag to a device that does not exist or is deleted, then the ManagementService shall report a configuration error.
- **FDS-CFG-02.17** When a client creates a tag configuration without a device and with valid configuration, the ManagementService shall store it and return the identifier of the new tag.
- **FDS-CFG-02.18** Where a client updates a tag configuration, the ManagementService shall allow the update to set the device of a tag without a device.
- **FDS-CFG-02.19** Where a client updates a tag configuration, the ManagementService shall allow the update to remove the device of the tag.
- **FDS-CFG-02.20** When a client lists tag configurations, the ManagementService shall include the tag configurations without a device.
- **FDS-CFG-02.21** The ManagementService shall leave a tag configuration without a device out of the configuration document of every device.
- **FDS-CFG-02.22** If a tag configuration update leaves out the device item, then the ManagementService shall report a configuration error.

### FDS-CFG-03 Stop and start reading · from URS-DAQ-03
- **FDS-CFG-03.1** When a client sets the enabled flag of a device configuration to false, the ManagementService shall keep all other items of that device configuration unchanged.
- **FDS-CFG-03.2** When a client sets the enabled flag of a device configuration, the ManagementService shall store the flag and return it in later reads.
- **FDS-CFG-03.3** When a client sets the enabled flag of a device configuration to false, the ManagementService shall keep the tag configurations of that device unchanged.

### FDS-CFG-04 Stop and start reading a tag · from URS-DAQ-04
- **FDS-CFG-04.1** When a client sets the enabled flag of a tag configuration, the ManagementService shall store the flag and return it in later reads.
- **FDS-CFG-04.2** When a client sets the enabled flag of a tag configuration to false, the ManagementService shall keep all other items of that tag configuration unchanged.

### FDS-CFG-05 Configuration errors · from URS-DAQ-05
- **FDS-CFG-05.1** If a create or update request contains configuration errors, then the ManagementService shall report every configuration error found in that request.
- **FDS-CFG-05.2** If a create or update request contains configuration errors, then the ManagementService shall reject it and leave the stored configuration unchanged.
- **FDS-CFG-05.3** The ManagementService shall name, for each reported configuration error, the configuration item that contains it.
- **FDS-CFG-05.4** If a create or update request cannot be read as a configuration, then the ManagementService shall report that the request is invalid and store nothing.
- ~~**FDS-CFG-05.5** The ManagementService shall check in a create or update request only that the required items are present, items have the right type, and enumeration items hold a defined value.~~ Replaced by FDS-CFG-05.16 (owner decision 2026-12-21, UI check).
- **FDS-CFG-05.6** If a create or update request gives a device a name that another device has, then the ManagementService shall report a configuration error.
- **FDS-CFG-05.7** If a create or update request gives a tag a name that another tag has, then the ManagementService shall report a configuration error.
- **FDS-CFG-05.8** The ManagementService shall require a device configuration to contain a name, a device type, and Settings.
- **FDS-CFG-05.9** The ManagementService shall require a tag configuration to contain a name, a tag type, a data type, and a Tag address.
- ~~**FDS-CFG-05.10** If a create or update request leaves out a required item, then the ManagementService shall report a configuration error.~~ Replaced by FDS-CFG-05.17 (owner decision 2026-12-21, UI check).
- **FDS-CFG-05.11** If a create or update request gives an enumeration item a value that is not a defined value, then the ManagementService shall report a configuration error.
- **FDS-CFG-05.12** The ManagementService shall compare names case-sensitively when it checks name uniqueness.
- **FDS-CFG-05.13** When a device configuration is deleted, the ManagementService shall allow a new device configuration to use the name of the deleted device.
- **FDS-CFG-05.14** If a create or update request gives a device an empty name, then the ManagementService shall report a configuration error for the name.
- **FDS-CFG-05.15** If a create or update request gives a tag an empty name, then the ManagementService shall report a configuration error for the name.
- ~~**FDS-CFG-05.16** The ManagementService shall check a create or update request only for present required items, non-empty names, right item types, and defined enumeration values.~~ Replaced by FDS-CFG-05.21 (owner decision 2026-12-22, tag name parts).
- **FDS-CFG-05.17** If a create or update request leaves out a required item or gives it no value, then the ManagementService shall report a configuration error that a value is required.
- **FDS-CFG-05.18** If a create or update request gives an optional item no value, then the ManagementService shall store the default value for that item.
- **FDS-CFG-05.19** If a create or update request gives a tag a name with an empty part before, between, or after its dots, then the ManagementService shall report a configuration error for the name.
- **FDS-CFG-05.20** When the ManagementService reports the configuration error of FDS-CFG-05.19, it shall log an entry at severity Error with the rejected tag name.
- **FDS-CFG-05.21** The ManagementService shall check a create or update request only for present required items, non-empty names, tag names without empty parts, right item types, and defined enumeration values.

### FDS-CFG-06 Kept across a restart · from URS-CFG-09
- **FDS-CFG-06.1** When the ManagementService restarts, it shall return every device configuration stored before the restart with unchanged items.
- **FDS-CFG-06.2** When the ManagementService restarts, it shall return every tag configuration stored before the restart with unchanged items.
- **FDS-CFG-06.3** When a create, update, or delete request has been confirmed to the client, the ManagementService shall keep its result across a restart.

### FDS-CFG-07 Configuration endpoint · from URS-DAQ-01
- **FDS-CFG-07.1** [PROPOSED] The ManagementService shall offer the configuration endpoint as defined in ADR-0002 section 5.
- **FDS-CFG-07.2** [PROPOSED] When a client calls the configuration endpoint for a stored device, the ManagementService shall return the configuration document with the device and all its tags.
- **FDS-CFG-07.3** [PROPOSED] The ManagementService shall return in the configuration document the enabled flag of the device and of each tag.
- **FDS-CFG-07.4** [PROPOSED] The ManagementService shall name the items of the configuration document by the rules of ADR-0002 section 1.
- **FDS-CFG-07.5** [PROPOSED] If a client calls the configuration endpoint for a device that does not exist, then the ManagementService shall report that the device does not exist.
- **FDS-CFG-07.6** [PROPOSED] When a client changes a configuration, the ManagementService shall return the changed configuration in the next call of the configuration endpoint.

### FDS-CFG-08 Scale · from URS-SYS-23
- **FDS-CFG-08.1** The ManagementService shall store 50 device configurations with 10,000 tag configurations in total.
- **FDS-CFG-08.2** Where a device has 10,000 tag configurations, the ManagementService shall return the configuration document for that device.

## Out of scope
- Login and roles (URS-CFG-11, 13) — later feature. This feature has no authentication (owner, 2026-12-16).
- Concurrent change rejection (URS-CFG-10) — owner decision, 2026-12-16.
- Audit trail (URS-SYS-19) — owner decision, 2026-12-16.
- Configuration change messages to the device services — owner decision, 2026-12-16.
- Start and stop commands to the device services — owner decision, 2026-12-16. Only the stored enabled flag is in scope.
- Import and export (URS-CFG-01 to 04, 12, 14, 15) — owner decision, 2026-12-16.
- Managing device containers — owner decision, 2026-12-16.
- Alarm configuration (alarm enabled, high and low alarm limits) — later feature, owner decision 2026-12-16.
- Bad quality for the tags of a deleted device — TagService will show it later, owner decision 2026-12-16.
- How the device service applies a loaded configuration — see [opc-ua-device.fds.md](../../Scada.OpcUaDeviceService/docs/specs/opc-ua-device.fds.md).

## Open questions
- ~~**Q-08**~~ Resolved in 0.3.0: the Bad quality of kept tags is shown by TagService later, out of scope here.
- Resolved 2026-12-16 by @ivu: Q-01 only required items and types are checked (05.5). Q-02 tags of a deleted device are kept (02.9). Q-03 invalid configuration is rejected (05.2). Q-04 device names unique among devices, tag names unique among all tags (05.6, 05.7). Q-05 identifier assigned at creation, never changes, error is "not found" (01.7, 02.10). Q-06 no time limit. Q-07 HTTPS with JSON, paths in the SDS.

## Changelog
- 0.8.0 2026-12-21 @ivu — Owner decision (UI check): an optional item with no value gets its default (05.18).
- 0.7.0 2026-12-21 @ivu — Owner decision (UI check): empty names are errors (05.14, 05.15), 05.5 replaced by 05.16, 05.10 replaced by 05.17 (a value is required).
- 0.6.0 2026-12-20 @ivu — Owner decision (SDS Q-09): only an explicit empty device removes it, a missing device item is an error (02.22).
- 0.5.0 2026-12-20 @ivu — Owner decision: tags without a device, new 02.17 to 02.21.
- 0.4.0 2026-12-16 @ivu — Owner answers to SDS questions: 01.5 reworded, new 01.8, 01.9, 02.12 to 02.16, 05.8 to 05.13.
- 0.3.0 2026-12-16 @ivu — Owner answers: Q-08 resolved (TagService later, out of scope), new 02.11 (tag list includes tags of deleted devices).
- 0.2.0 2026-12-16 @ivu — Owner answers: Q-01 to Q-07 resolved, 02.8 struck, new 01.7, 02.9, 02.10, 05.5 to 05.7, Q-08, field Terms, alarm configuration out of scope.
- 0.1.0 2026-12-16 @ivu — Initial draft: FDS-CFG-01 to 08, Q-01 to Q-07.
