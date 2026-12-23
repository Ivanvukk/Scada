---
title: Event and alarm views
level: FDS
area: VIEW
project: Scada.ManagementService
parents: [URS-EVT-05, URS-ALM-08]
status: Draft
owner: "@ivu"
version: 0.3.0
last_updated: 2026-12-23
---

# Event and alarm views — Functional Design

The UI shows the latest event records and the active alarms of all devices in two tabs, as decided in [ADR-0006](../../../../docs/adr/0006-reading-events-and-alarms-from-the-ui.md).

## Terms
"The UI" is the configuration UI of [configuration-ui.fds.md](configuration-ui.fds.md). Event record and Alarm have the meaning given in [events.urs.md](../../../../docs/requirements/events.urs.md) and [alarms.urs.md](../../../../docs/requirements/alarms.urs.md).

- **Events tab:** the tab of the UI that lists the latest event records.
- **Alarms tab:** the tab of the UI that lists the active alarms.

## Requirements

### FDS-VIEW-01 Forwarding · from URS-EVT-05, URS-ALM-08
- **FDS-VIEW-01.1** When the UI asks for the latest event records, the ManagementService shall forward the request to the EventService and return its answer unchanged.
- **FDS-VIEW-01.2** When the UI asks for the active alarms, the ManagementService shall forward the request to the AlarmService and return its answer unchanged.
- **FDS-VIEW-01.3** If the EventService cannot be reached, then the ManagementService shall answer the UI that it cannot be reached.
- **FDS-VIEW-01.4** If the AlarmService cannot be reached, then the ManagementService shall answer the UI that it cannot be reached.
- **FDS-VIEW-01.5** If the EventService does not answer within 10 s, then the ManagementService shall answer the UI that the EventService cannot be reached.
- **FDS-VIEW-01.6** If the AlarmService does not answer within 10 s, then the ManagementService shall answer the UI that the AlarmService cannot be reached.

### FDS-VIEW-02 Events tab · from URS-EVT-05
- **FDS-VIEW-02.1** The UI shall offer an Events tab of its own.
- **FDS-VIEW-02.2** When the Events tab opens, the UI shall show the latest event records as a table, latest first.
- **FDS-VIEW-02.3** The UI shall show in the Events table the columns device time, device, severity, event type, message, and alarm (yes or no).
- **FDS-VIEW-02.4** When the user presses Refresh in the Events tab, the UI shall load the Events table again.
- **FDS-VIEW-02.5** The UI shall not reload the Events table on its own.

### FDS-VIEW-03 Alarms tab · from URS-ALM-08
- **FDS-VIEW-03.1** The UI shall offer an Alarms tab of its own.
- **FDS-VIEW-03.2** When the Alarms tab opens, the UI shall show the active alarms as a table, latest change first.
- **FDS-VIEW-03.3** The UI shall show in the Alarms table the columns time of latest change, device, severity, message, and device alarm or System alarm.
- **FDS-VIEW-03.4** When the user presses Refresh in the Alarms tab, the UI shall load the Alarms table again.
- **FDS-VIEW-03.5** The UI shall not reload the Alarms table on its own.

### FDS-VIEW-04 Shared display · from URS-EVT-05, URS-ALM-08
- **FDS-VIEW-04.1** The UI shall show times in the Events and Alarms tabs in the local time of the browser.
- **FDS-VIEW-04.2** The UI shall name the time zone in the header of each time column.
- **FDS-VIEW-04.3** The UI shall show a device in the Events and Alarms tabs by its name from the Device configuration.
- **FDS-VIEW-04.4** If a device has no Device configuration, then the UI shall show its device id.
- **FDS-VIEW-04.5** If the EventService cannot be reached, then the UI shall show in the Events tab a message that the events cannot be reached.
- **FDS-VIEW-04.6** If the AlarmService cannot be reached, then the UI shall show in the Alarms tab a message that the alarms cannot be reached.
- **FDS-VIEW-04.7** While one of the two tabs shows a message that its service cannot be reached, the other tabs of the UI shall keep working.
- **FDS-VIEW-04.8** If there are no event records to show, then the UI shall show "No events" in the Events tab instead of an empty table.
- **FDS-VIEW-04.9** If there are no active alarms, then the UI shall show "No active alarms" in the Alarms tab instead of an empty table.
- **FDS-VIEW-04.10** While the UI loads the table of a tab, the UI shall show "Loading…" in that tab.
- **FDS-VIEW-04.11** If the EventService or AlarmService answers that a request failed, then the UI shall show in that tab that the request failed, as FDS-UI-11.2 (configuration-ui.fds.md) states.
- **FDS-VIEW-04.12** If the device list cannot be loaded, then the UI shall still show the table with device ids in place of device names.

## Out of scope
- Time ranges and views of one device (URS-EVT-04, URS-ALM-06, URS-ALM-07) — later step.
- Acknowledgement of alarms — later alarm-management step.
- Automatic reload — the user presses Refresh (owner decision 2026-12-23).
- Login and roles — as in the configuration UI.
- More than 100 rows — owner decision 2026-12-23.

## Open questions
None.

## Changelog
- 0.3.0 2026-12-23 @ivu — Owner decisions 2026-12-23: 10 s timeout (01.5, 01.6), failed request and device list failure (04.11, 04.12).
- 0.2.0 2026-12-23 @ivu — Owner decisions 2026-12-23: empty and loading messages (04.8 to 04.10).
- 0.1.0 2026-12-23 @ivu — Initial draft (owner decisions 2026-12-23, ADR-0006).
