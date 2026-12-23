# Backlog

Owner-accepted work that is not yet specified or scheduled. Each item becomes URS, FDS, or SDS lines when it is picked up.

- **Configuration changed messages** (added 2026-12-22): ManagementService sends `DeviceConfigurationChanged` and `TagConfigurationChanged` (ADR-0002) to the device service of the changed device after a save. The device service already consumes them, but nothing sends them, so a saved change reaches a device only at its next start.
- **End-to-end alarm test** (added 2026-12-23): an integration test where a real alarm condition from an OPC UA server reaches the device service and ends up as an `alarm_events` row and an `events` row with `is_alarm` true. OPC PLC has no Euromap77 Interface, so it needs a small OPC UA test server with one Interface and one alarm condition (was SDS-CMP-217, 218 in companion-interfaces.sds.md).
