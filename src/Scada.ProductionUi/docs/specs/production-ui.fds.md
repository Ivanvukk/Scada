---
title: Production UI
level: FDS
area: PUI
project: Scada.ProductionUi
parents: [URS-JOB-04, URS-JOB-05, URS-TWT-03, URS-MLD-01]
status: Draft
owner: "@ivu"
version: 0.3.0
last_updated: 2026-12-25
---

# Production UI — Functional Design

The Production UI is the web UI in which Operators and Shift supervisors work with production jobs through the JobService ([ADR-0008](../../../../docs/adr/0008-production-ui-and-job-service.md)) and watch tags through the TagService [PROPOSED].

## Terms
- **Production UI:** the screens for production work, shown in a browser and separate from the configuration UI.
- **Jobs view:** the view of the Production UI that shows and edits jobs, defined in [jobs.fds.md](../../../Scada.JobService/docs/specs/jobs.fds.md).
- **Tag watch view:** the view of the Production UI that shows watched tags, defined in [tag-watch.fds.md](../../../Scada.TagService/docs/specs/tag-watch.fds.md).
- **Moulding view:** the view of the Production UI that lists the EUROMAP 77 devices, defined in [moulding.fds.md](../../../Scada.TagService/docs/specs/moulding.fds.md).

## Requirements

### FDS-PUI-01 Frame of the UI · from URS-JOB-04, URS-JOB-05, URS-TWT-03, URS-MLD-01
- **FDS-PUI-01.1** The Production UI shall be a web UI that runs in a browser.
- **FDS-PUI-01.2** The Production UI shall offer a Jobs tab to show the Jobs view.
- ~~**FDS-PUI-01.3** The Production UI shall offer the Jobs tab as its only tab.~~ Removed in 0.2.0 — Tag watch tab added (owner decision 2026-12-25).
- **FDS-PUI-01.4** When the user opens the Production UI, it shall show the Jobs view.
- **FDS-PUI-01.5** The Production UI shall offer a Tag watch tab to show the Tag watch view.
- **FDS-PUI-01.6** The Production UI shall offer a Moulding tab to show the Moulding view.

### FDS-PUI-02 JobService not reachable or failing · from URS-JOB-04, URS-JOB-05
- **FDS-PUI-02.1** If the JobService cannot be reached, then the Production UI shall show a message that the JobService cannot be reached.
- **FDS-PUI-02.2** If the JobService returns a server error, then the Production UI shall show that the request failed.

## Out of scope
- Login and roles — the product has no user accounts yet.
- Other production screens (alarms) — later step.
- The jobs view lines — see [jobs.fds.md](../../../Scada.JobService/docs/specs/jobs.fds.md).

## Open questions
None.

## Changelog
- 0.3.0 2026-12-25 @ivu — Moulding tab: added FDS-PUI-01.6, parent URS-MLD-01, Term "Moulding view".
- 0.2.0 2026-12-25 @ivu — Tag watch tab: struck FDS-PUI-01.3, added FDS-PUI-01.5.
- 0.1.0 2026-12-24 @ivu — Initial draft, frame of the Production UI (ADR-0008).
