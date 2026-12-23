---
title: Event and alarm views
level: SDS
area: VIEW
project: Scada.ManagementService
parents: [event-alarm-views.fds.md]
status: Draft
owner: "@ivu"
version: 0.2.0
last_updated: 2026-12-23
---

# Event and alarm views — Software Design

The Events and Alarms tabs are implemented by endpoints in `Scada.ManagementService` that forward to the EventService and AlarmService, and by pages in its React UI, following [ADR-0006](../../../../docs/adr/0006-reading-events-and-alarms-from-the-ui.md) and the conventions of [configuration-ui.sds.md](configuration-ui.sds.md). UI names are relative to `ui/src`.

## Design

### Forwarding
- **SDS-VIEW-01** (FDS-VIEW-01.1, 01.2) Class `EventAlarmEndpoints` [PROPOSED] in `Endpoints/EventAlarmEndpoints.cs` shall map `GET /api/events/latest` and `GET /api/alarms/active`, called from `Program.cs` beside `MapDeviceEndpoints`.
- **SDS-VIEW-02** (FDS-VIEW-01.1) The events handler shall send `GET /api/events/latest` to the `HttpClient` named `EventService` [PROPOSED].
- **SDS-VIEW-03** (FDS-VIEW-01.2) The alarms handler shall send `GET /api/alarms/active` to the `HttpClient` named `AlarmService` [PROPOSED].
- **SDS-VIEW-04** (FDS-VIEW-01.1, 01.2) Each handler shall answer with the status code, `Content-Type`, and body bytes of the upstream response, unchanged.
- **SDS-VIEW-05** (FDS-VIEW-01.3, 01.4) If the `HttpClient` throws `HttpRequestException`, then the handler shall answer HTTP 502 with an empty body.
- **SDS-VIEW-06** (FDS-VIEW-01.1, 01.2) `Program.cs` shall register both clients with `AddHttpClient`, using the `BaseAddress` from the options of SDS-VIEW-07.
- **SDS-VIEW-41** (FDS-VIEW-01.5) `Program.cs` shall set `HttpClient.Timeout` to 10 seconds on both named clients, in the `AddHttpClient` registration of SDS-VIEW-06.
- **SDS-VIEW-42** (FDS-VIEW-01.6) If the `HttpClient` throws `TaskCanceledException` while `HttpContext.RequestAborted` is not cancelled, then the handler shall answer HTTP 502 with an empty body, as in SDS-VIEW-05.
- **SDS-VIEW-07** (FDS-VIEW-01.1, 01.2) Options class `ServiceEndpointOptions` [PROPOSED] shall bind `Services:EventService:BaseUrl` and `Services:AlarmService:BaseUrl` [PROPOSED] and fail `ValidateOnStart` unless each is an absolute URI.

### API client
- **SDS-VIEW-08** (FDS-VIEW-02.2) Module `api/eventsApi.ts` [PROPOSED] shall export `getLatestEvents`, which calls `GET /api/events/latest` through `request` and returns `ApiResult<EventDto[]>`.
- **SDS-VIEW-09** (FDS-VIEW-03.2) Module `api/alarmsApi.ts` [PROPOSED] shall export `getActiveAlarms`, which calls `GET /api/alarms/active` through `request` and returns `ApiResult<AlarmDto[]>`.
- **SDS-VIEW-10** (FDS-VIEW-02.3, 03.3) `api/types.ts` shall declare `EventDto` and `AlarmDto` with the camelCase members of SDS-EVT-52 and SDS-ALM-62, where `deviceTime` is an ISO string and `kind` is `0` or `1`.
- **SDS-VIEW-11** (FDS-VIEW-04.5, 04.6) `request` in `api/apiResult.ts` shall map status `502` to `unreachable`, as SDS-UI-12 does for no response, ahead of the `serverError` mapping of SDS-UI-56.
- **SDS-VIEW-12** (FDS-VIEW-04.10) `useApiLoad` shall also return `loading`, which is true from the start of a request until its answer, so that a reload shows it again.

### Tabs and routes
- **SDS-VIEW-13** (FDS-VIEW-02.1, 03.1) The `TabList` of `AppShell` shall show the tabs "Events" and "Alarms" after "Tags", built as in SDS-UI-60.
- **SDS-VIEW-14** (FDS-VIEW-02.1, 03.1) `AppShell` shall select and navigate to `/events` and `/alarms` for these tabs, extending `TabName` as in SDS-UI-61 and SDS-UI-62.
- **SDS-VIEW-15** (FDS-VIEW-02.1, 03.1) `routes.tsx` shall add the routes `/events` and `/alarms` for `EventListPage` and `AlarmListPage` inside the layout route, as in SDS-UI-50.

### Pages
- **SDS-VIEW-16** (FDS-VIEW-02.2) `events/EventListPage` [PROPOSED] shall load `getLatestEvents` with `useApiLoad` on mount and show the records in answer order in a Fluent `DataGrid` as in SDS-UI-14, with no sorting and no pager.
- **SDS-VIEW-17** (FDS-VIEW-02.3) `EventListPage` shall show the columns device time, device, severity, event type name, message, and alarm as "Yes" or "No" as in SDS-UI-87.
- **SDS-VIEW-18** (FDS-VIEW-03.2) `alarms/AlarmListPage` [PROPOSED] shall load `getActiveAlarms` with `useApiLoad` on mount and show the alarms in answer order in a Fluent `DataGrid`, with no sorting and no pager.
- **SDS-VIEW-19** (FDS-VIEW-03.3) `AlarmListPage` shall show the columns time of latest change, device, severity, message, and "Device alarm" for `kind` 0 or "System alarm" for `kind` 1.
- **SDS-VIEW-20** (FDS-VIEW-02.4, 03.4) Each page shall give `PageHeader` a "Refresh" action that calls `reload` of its table load and of the device load of SDS-VIEW-24.
- **SDS-VIEW-21** (FDS-VIEW-02.5, 03.5) Each page shall start a load only on mount and on Refresh, with no timer and no focus or visibility listener.
- **SDS-VIEW-22** (FDS-VIEW-04.10) While `loading` of the table load or the device load is true, each page shall show the text "Loading…" instead of the table.
- **SDS-VIEW-23** (FDS-VIEW-04.8) If the answer is an empty list, then `EventListPage` shall show "No events" instead of the table, as in SDS-UI-17.
- **SDS-VIEW-39** (FDS-VIEW-04.9) If the answer is an empty list, then `AlarmListPage` shall show "No active alarms" instead of the table, as in SDS-UI-17.
- **SDS-VIEW-24** (FDS-VIEW-04.3, 04.4) Each page shall load `getDevices` and show the device name of the row's `deviceId`, or the `deviceId` if the answer holds no such device.
- **SDS-VIEW-43** (FDS-VIEW-04.11) On a `serverError` result of the table load, each page shall show the toast of SDS-UI-57 instead of the table, with `request` mapping the status as in SDS-UI-56.
- **SDS-VIEW-44** (FDS-VIEW-04.12) If the device load of SDS-VIEW-24 returns any result other than `ok`, then each page shall still show the table, with the `deviceId` in the device column.
- **SDS-VIEW-25** (FDS-VIEW-04.1) Module `time.ts` [PROPOSED] shall export `formatLocalTime(iso)`, which returns `new Date(iso).toLocaleString()`, so the browser's locale and zone apply.
- **SDS-VIEW-26** (FDS-VIEW-04.2) The header of each time column shall be its text followed by the zone from `Intl.DateTimeFormat().resolvedOptions().timeZone` in parentheses.
- **SDS-VIEW-27** (FDS-VIEW-04.5, 04.6, 04.7) On an `unreachable` result of the table load, each page shall show `UnreachableBanner` with its own text instead of the table, leaving all state outside the page unchanged.
- **SDS-VIEW-28** (FDS-VIEW-04.5, 04.6) `UnreachableBanner` shall take an optional `text` property [PROPOSED] that replaces `texts.configurationUnreachable`.
- **SDS-VIEW-29** (FDS-VIEW-04.5, 04.6, 04.8, 04.9, 04.10) `texts.ts` shall hold the tab names, column headers, "Refresh", "Loading…", "No events", "No active alarms", and the two unreachable messages, as SDS-UI-04 requires.

### Tests
- **SDS-VIEW-30** (FDS-VIEW-01.1, 01.2) Integration test class `EventAlarmForwardingTests` [PROPOSED] shall call both paths against a stub upstream and assert that status, content type, and body equal the stub's, also for status 404.
- **SDS-VIEW-31** (FDS-VIEW-01.3, 01.4) An integration test shall point each base address at a closed port and assert HTTP 502 on the matching path.
- **SDS-VIEW-32** (FDS-VIEW-01.1, 01.2) An integration test shall start the host without each key in turn and assert that start-up throws.
- **SDS-VIEW-33** (FDS-VIEW-01.1, 01.2) `ManagementServiceFactory` shall set both base addresses.
- **SDS-VIEW-40** (FDS-VIEW-01.1, 01.2) The test rig shall provide a stub upstream as a minimal `WebApplication` on `127.0.0.1` with a free port.
- **SDS-VIEW-45** (FDS-VIEW-01.5) An integration test shall resolve each named client from `IHttpClientFactory` and assert that its `Timeout` is 10 seconds.
- **SDS-VIEW-46** (FDS-VIEW-01.6) An integration test shall let the stub upstream delay its answer past a shortened `Timeout`, set in the test factory, and assert HTTP 502 on each path.
- **SDS-VIEW-34** (FDS-VIEW-02.1, 03.1) Vitest tests in `AppShell.test.tsx` shall assert the two tabs, their selection by path, and the navigation on selection.
- **SDS-VIEW-35** (FDS-VIEW-02.2, 02.3, 02.4, 02.5, 04.8, 04.10) Vitest tests in `events/EventListPage.test.tsx` shall assert the columns, row order, "Loading…", "No events", the reload on Refresh, and no request without it.
- **SDS-VIEW-36** (FDS-VIEW-03.2, 03.3, 03.4, 03.5, 04.9, 04.10) Vitest tests in `alarms/AlarmListPage.test.tsx` shall assert the columns, row order, both kinds, "Loading…", "No active alarms", the reload on Refresh, and no request without it.
- **SDS-VIEW-37** (FDS-VIEW-04.1, 04.2, 04.3, 04.4) Vitest tests shall assert the local-time text, the zone in the time column header, the device name, and the device id for an unknown device.
- **SDS-VIEW-38** (FDS-VIEW-04.5, 04.6, 04.7) Vitest tests shall assert that status 502 gives the page-specific message and that the Devices tab still lists devices while the Events tab shows it.
- **SDS-VIEW-47** (FDS-VIEW-04.11) Vitest tests shall assert that status 500 on each page gives the error toast of SDS-UI-57 and no table.
- **SDS-VIEW-48** (FDS-VIEW-04.12) Vitest tests shall assert that a failed device load still shows the table with device ids on each page.

## Notes
- **Test lines:** SDS-VIEW-30 to 33, 45, and 46 carry xUnit `Requirement` traits. SDS-VIEW-34 to 38, 47, and 48 are Vitest tests whose titles begin with the FDS ID, as in the Notes of configuration-ui.sds.md.
- **Deployment:** `deploy/` holds no file for the ManagementService, so this SDS has no deployment lines.

## Open questions
- ~~**Q-01**~~ Resolved in 0.2.0: other error status is a failed request as FDS-UI-11.2 (SDS-VIEW-43).
- ~~**Q-02**~~ Resolved in 0.2.0: failed device load shows the table with device ids (SDS-VIEW-44).

## Changelog
- 0.2.0 2026-12-23 @ivu — SDS-VIEW-27 limited to the table load. FDS-VIEW-01.5, 01.6, 04.11, 04.12: timeout and 502 (41, 42), error display (43, 44), tests (45 to 48). Q-01, Q-02 closed.
- 0.1.1 2026-12-23 @ivu — Line-rule fixes: SDS-VIEW-23 split (39), 27 reworded, 33 split (40).
- 0.1.0 2026-12-23 @ivu — Initial draft (event-alarm-views.fds.md 0.2.0, ADR-0006).
