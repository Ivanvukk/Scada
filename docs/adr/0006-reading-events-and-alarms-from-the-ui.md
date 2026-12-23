# ADR-0006: Reading events and alarms from the UI

- **Status:** Accepted
- **Date:** 2026-12-23
- **Decided by:** @ivu
- **Applies to:** the EventService, the AlarmService, the ManagementService, and the UI it serves.
- **Builds on:** [ADR-0003](0003-configuration-ui-react.md) (UI served by ManagementService, one origin) and [ADR-0004](0004-event-store-and-event-sourced-alarms.md) (each service reads only its own database).

## Context

The owner wants the UI to show the latest events and the active alarms of all devices, each in its own tab (owner decision 2026-12-23).

The events are in the EventService database, and the alarm state is in the AlarmService database. ADR-0004 lets a service read only its own tables, so the ManagementService must not query them. ADR-0003 serves the UI from the ManagementService on one origin, so the browser should not call other services itself.

## Decision

1. **The EventService** offers a read endpoint over HTTP that returns the latest event records of all devices, newest first.
2. **The AlarmService** offers a read endpoint over HTTP that returns the active alarms of all devices, latest change first.
3. **The ManagementService** forwards UI requests under `/api/events` and `/api/alarms` to these endpoints unchanged. The UI calls only its own origin. The ManagementService holds no event or alarm data and adds no logic.
4. The addresses of the EventService and the AlarmService are configuration of the ManagementService.
5. The read endpoints only read. They never change a stored record or the alarm state.
6. The UI shows device names from the device list it already loads from the ManagementService. The read endpoints return the device id only.
7. The paths, the number of rows, the response fields, and the behaviour when a service cannot be reached are set in the FDS and SDS of each service.

## Alternatives considered

- **The UI calls the EventService and the AlarmService directly.** Rejected: it needs CORS and three addresses in the UI, against the one origin of ADR-0003.
- **The ManagementService reads both databases.** Rejected: one service would read another service's tables, against ADR-0004, and it would need read roles in two more databases.
- **A separate API gateway.** Rejected for now: one more container for two read paths.

## Consequences

- **Positive:** each database stays private to its service. The UI keeps one origin and needs no CORS.
- **Negative:** the ManagementService depends on two more services for these two tabs. When one is down, only its tab fails.
- **Neutral:** later viewing needs, such as a time range or one device (URS-EVT-04, URS-ALM-06, URS-ALM-07), extend the same endpoints.

## Follow-up

- URS line for viewing the latest events of all devices (events.urs.md). The active alarms of all devices are URS-ALM-08 already.
- FDS and SDS: a read endpoint in the EventService (event-history) and in the AlarmService (alarm-state), forwarding and two UI tabs in the ManagementService (configuration-ui).
