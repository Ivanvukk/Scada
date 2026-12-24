---
title: Production UI
level: FDS
area: PUI
project: Scada.ProductionUi
parents: [URS-JOB-04, URS-JOB-05]
status: Draft
owner: "@ivu"
version: 0.1.0
last_updated: 2026-12-24
---

# Production UI — Functional Design

The Production UI is the web UI in which Operators and Shift supervisors work with production jobs, using only the JobService ([ADR-0008](../../../../docs/adr/0008-production-ui-and-job-service.md)).

## Terms
- **Production UI:** the screens for production work, shown in a browser and separate from the configuration UI.
- **Jobs view:** the view of the Production UI that shows and edits jobs, defined in [jobs.fds.md](../../../Scada.JobService/docs/specs/jobs.fds.md).

## Requirements

### FDS-PUI-01 Frame of the UI · from URS-JOB-04, URS-JOB-05
- **FDS-PUI-01.1** The Production UI shall be a web UI that runs in a browser.
- **FDS-PUI-01.2** The Production UI shall offer a Jobs tab to show the Jobs view.
- **FDS-PUI-01.3** The Production UI shall offer the Jobs tab as its only tab.
- **FDS-PUI-01.4** When the user opens the Production UI, it shall show the Jobs view.

### FDS-PUI-02 JobService not reachable or failing · from URS-JOB-04, URS-JOB-05
- **FDS-PUI-02.1** If the JobService cannot be reached, then the Production UI shall show a message that the JobService cannot be reached.
- **FDS-PUI-02.2** If the JobService returns a server error, then the Production UI shall show that the request failed.

## Out of scope
- Login and roles — the product has no user accounts yet.
- Other production screens (alarms, live values) — later step.
- The jobs view lines — see [jobs.fds.md](../../../Scada.JobService/docs/specs/jobs.fds.md).

## Open questions
None.

## Changelog
- 0.1.0 2026-12-24 @ivu — Initial draft, frame of the Production UI (ADR-0008).
