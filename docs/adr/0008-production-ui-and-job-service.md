# ADR-0008: Production UI and JobService

- **Status:** Proposed
- **Date:** 2026-12-24
- **Decided by:** @ivu (decisions 1 to 6, 2026-12-24, and decisions 7 and 8, 2026-12-25). Awaiting sign-off of the written ADR.
- **Applies to:** the new `Scada.JobService`, the new Production UI, the ManagementService and its configuration UI.
- **Builds on:** [ADR-0003](0003-configuration-ui-react.md), which left the operator client open, and [ADR-0004](0004-event-store-and-event-sourced-alarms.md), section on private databases.
- **Amends:** [ADR-0002](0002-message-wire-contract.md), amendment 16 (the sender of job method calls).

## Context

Production jobs ([jobs.urs.md](../requirements/jobs.urs.md)) are work of Operators and Shift supervisors, not configuration. The first version put them in the ManagementService and in a Jobs tab of the configuration UI. The owner decided on 2026-12-24 that jobs belong to production and get their own service and their own UI.

## Decision

1. **A new service, `Scada.JobService`,** owns production jobs. It stores them in its own database and is the only service that reads it. The ManagementService holds no jobs.
2. **The JobService sends a job** by sending a `MethodCallRequest` on `scada.device.{deviceId}.call` and reading the `MethodCallResponse` on its own reply queue. The device service makes the OPC UA call. ADR-0002 amendment 16 names the JobService as the sender.
3. **The JobService reads device data** (the device list, the device profile, and the machine description) from the existing HTTPS interface of the ManagementService when it needs it. It keeps no copy. The ManagementService address is configuration of the JobService.
4. **A new Production UI** is a React single-page application for all production screens of Operators and Shift supervisors. Its first screen is the jobs view. A separate static host serves it. The browser calls the JobService directly, so the JobService allows requests from the Production UI origin (CORS).
5. **Shared UI code** lives in one shared npm package used by the configuration UI and the Production UI.
6. **The configuration UI** loses its Jobs tab. It stays the Process engineer's UI of ADR-0003.
7. **Current tag values come from a new `Scada.TagService`** (added 2026-12-25), the TagService that ADR-0002 already names as a reader of `scada.tag-values`. Its first scope is only to keep the latest value of each tag in memory and serve it, with the tag list read from the ManagementService, to the Production UI's Tag watch tab. The browser calls it directly, with CORS like the JobService. Writes from the TagService stay out of this scope.
8. **The Moulding faceplate uses the TagService** (added 2026-12-25). The TagService reads EUROMAP 77 devices and their machine descriptions from the ManagementService, and sends the faceplate's method calls as `MethodCallRequest` through the device service, as ADR-0002 already names it the sender.

## Alternatives considered

- **Jobs stay in the ManagementService, only the UI moves.** Rejected by the owner: jobs are not configuration.
- **The JobService serves the Production UI on one origin.** Rejected by the owner: the Production UI hosts all production screens, not only jobs, so it gets its own host.
- **Copy shared UI code into each UI.** Rejected by the owner in favour of one shared package.

## Consequences

- **Positive:** configuration and production are separate. Each service owns its own data.
- **Negative:** one more service, one more database, and one more container. The Production UI needs the JobService address and CORS. Job views fail when the ManagementService cannot be reached, because device data comes from it.
- **Neutral:** later production screens (alarms, live values) are added to the Production UI. Each service they call allows the Production UI origin.

## Follow-up

- FDS and SDS for the TagService (Tag watch, [tag-watch.urs.md](../requirements/tag-watch.urs.md)).
- FDS and SDS for the JobService (jobs) and the Production UI. Jobs lines removed from the ManagementService specs and code.
- SDS: the static host, how the Production UI learns the JobService address, the CORS configuration, and the layout of the npm workspace.
