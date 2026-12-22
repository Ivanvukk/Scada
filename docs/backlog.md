# Backlog

Owner-accepted work that is not yet specified or scheduled. Each item becomes URS, FDS, or SDS lines when it is picked up.

- **Configuration changed messages** (added 2026-12-22): ManagementService sends `DeviceConfigurationChanged` and `TagConfigurationChanged` (ADR-0002) to the device service of the changed device after a save. The device service already consumes them, but nothing sends them, so a saved change reaches a device only at its next start.
