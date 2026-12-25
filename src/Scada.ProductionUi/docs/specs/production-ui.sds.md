---
title: Production UI
level: SDS
area: PUI
project: Scada.ProductionUi
parents: [production-ui.fds.md]
status: Draft
owner: "@ivu"
version: 0.3.0
last_updated: 2026-12-25
---

# Production UI — Software Design

The Production UI [PROPOSED] is a React single-page application in TypeScript, served by a static nginx container and calling the JobService of [jobs.sds.md](../../../Scada.JobService/docs/specs/jobs.sds.md) and the TagService of [tag-watch.sds.md](../../../Scada.TagService/docs/specs/tag-watch.sds.md) directly ([ADR-0008](../../../../docs/adr/0008-production-ui-and-job-service.md)). Names are relative to `src/Scada.ProductionUi/src`.

## Design

### Project and hosting
- **SDS-PUI-01** (FDS-PUI-01.1) [PROPOSED] Project `src/Scada.ProductionUi` (package `scada-production-ui`) shall use React, TypeScript `strict`, Fluent UI 9, Vite, and Vitest in the versions of `Scada.ManagementService/ui/package.json`, and build to `dist`.
- **SDS-PUI-02** (FDS-PUI-01.1) [PROPOSED] `src/Scada.ProductionUi/Dockerfile` shall build `dist` with the root workspace of SDS-PUI-12 and copy it into an image from `nginx:alpine`.
- **SDS-PUI-03** (FDS-PUI-01.1, 01.4) [PROPOSED] `nginx.conf` shall serve `index.html` for every path that is no file, so a reload of any path opens the application.
- **SDS-PUI-04** (FDS-PUI-01.1, 02.1) [PROPOSED] `main.tsx` shall fetch `/config.json` and read `jobServiceUrl` before it renders.
- **SDS-PUI-23** (FDS-PUI-01.1) [PROPOSED] The static host shall serve `/config.json` from a file that a site replaces in the container.
- **SDS-PUI-05** (FDS-PUI-01.1) [PROPOSED] `public/config.json` shall set `jobServiceUrl` to `https://localhost:5103`.
- **SDS-PUI-24** (FDS-PUI-01.1) [PROPOSED] The Vite dev server shall use port 5174.

### Frame
- **SDS-PUI-07** (FDS-PUI-01.2, 01.5, 01.6) [PROPOSED] Component `AppShell` shall render a header bar with `texts.appTitle` and a Fluent `TabList` with the tabs "Jobs", "Tag watch", and "Moulding", above an `<Outlet />`.
- **SDS-PUI-25** (FDS-PUI-01.2, 01.5, 01.6) [PROPOSED] `AppShell` shall navigate to `/`, `/tag-watch`, or `/moulding` on tab selection and select the tab that matches the path.
- **SDS-PUI-27** (FDS-PUI-01.6) [PROPOSED] `routes.tsx` shall map the path `/moulding` to `MouldingView` of moulding.sds.md inside the layout route of `AppShell`.
- **SDS-PUI-28** (FDS-PUI-01.6) [PROPOSED] `AppShell` shall select the tab "Moulding" for `/moulding` and every path below it.
- **SDS-PUI-26** (FDS-PUI-01.5) [PROPOSED] `routes.tsx` shall map the path `/tag-watch` to `TagWatchView` of tag-watch.sds.md inside the layout route of `AppShell`.
- **SDS-PUI-08** (FDS-PUI-01.4) [PROPOSED] `routes.tsx` shall map the path `/` to `JobListPage` of jobs.sds.md inside the layout route of `AppShell`, with the tab "Jobs" selected.
- **SDS-PUI-09** (FDS-PUI-01.1) [PROPOSED] Module `texts.ts` shall hold every text shown by the application in English, so no component contains a literal text.
- **SDS-PUI-10** (FDS-PUI-01.1) [PROPOSED] The application root shall wrap all routes in one Fluent `FluentProvider` with `theme` of `@scada/ui-shared` and hold one Fluent `Toaster` with the id of `toaster.ts`.

### JobService not reachable or failing
- **SDS-PUI-11** (FDS-PUI-02.1, 02.2) [PROPOSED] Every JobService request of the UI shall go through `request` of `@scada/ui-shared` with the `jobServiceUrl` of SDS-PUI-04 as prefix, and its `unreachable` and `serverError` results drive SDS-PUI-18 and 19.
- **SDS-PUI-18** (FDS-PUI-02.1) Each screen that calls the JobService shall show `UnreachableBanner` with `texts.jobServiceUnreachable` on an `unreachable` result of any request, as SDS-JOB-76 states for the jobs view.
- **SDS-PUI-19** (FDS-PUI-02.2) Each screen shall call `useResultFeedback` with `texts.requestFailed`, which shows the error `Toast` on a `serverError` result.

### Shared UI package
- **SDS-PUI-12** (FDS-PUI-01.1) [PROPOSED] A `package.json` and one `package-lock.json` at the repository root shall declare the npm workspaces `src/Scada.UiShared`, `src/Scada.ManagementService/ui`, and `src/Scada.ProductionUi`.
- **SDS-PUI-13** (FDS-PUI-01.1) [PROPOSED] Package `@scada/ui-shared` in `src/Scada.UiShared` shall export TypeScript source through `src/index.ts`, with no build step of its own, so Vite and Vitest of each UI compile it.
- **SDS-PUI-14** (FDS-PUI-01.1, 02.1, 02.2) [PROPOSED] `@scada/ui-shared` shall hold `api/apiResult.ts`, `api/useApiLoad.ts`, `time.ts`, `theme.ts`, `PageHeader.tsx`, and `ConfirmDialog.tsx` as moved from the configuration UI.
- **SDS-PUI-15** (FDS-PUI-02.1, 02.2) [PROPOSED] `@scada/ui-shared` shall hold `errors/ErrorSummary.tsx`, `errors/FieldError.tsx`, `errors/UnreachableBanner.tsx`, `errors/useResultFeedback.tsx`, and `errors/toaster.ts` as moved from the configuration UI.
- **SDS-PUI-16** (FDS-PUI-02.1, 02.2) [PROPOSED] Shared components and hooks shall take every UI text as a parameter, such as the unreachable text, `requestFailed`, the field labels of `ErrorSummary`, and the button texts of `ConfirmDialog`.
- **SDS-PUI-17** (FDS-PUI-01.1) [PROPOSED] `@scada/ui-shared` shall hold the test helpers `api/fetchDouble.ts`, `testSetup.ts`, and `testCss.ts`, while `renderAt` stays in each UI, as it renders that UI's routes.

### Tests
- **SDS-PUI-20** (FDS-PUI-01.2, 01.4, 01.5) Vitest tests in `AppShell.test.tsx` shall assert both tabs, the selected tab per path, and the view shown at `/` and `/tag-watch`.
- **SDS-PUI-21** (FDS-PUI-02.1, 02.2) Vitest tests in `errors.test.tsx` shall assert the banner text for a failed fetch and the toast for a 500 answer.
- **SDS-PUI-29** (FDS-PUI-01.6) Vitest tests in `AppShell.test.tsx` shall assert the Moulding tab, its selection for faceplate paths, and the view shown at `/moulding`.
- **SDS-PUI-22** (FDS-PUI-01.1, 02.1) Vitest tests in `config.test.ts` shall assert the read of `jobServiceUrl` from `/config.json`.

## Notes
- **Test lines:** SDS-PUI-20 to 22 are Vitest tests whose titles begin with the FDS ID, as in configuration-ui.sds.md.
- **Scripts:** root `npm ci` installs all workspaces, then `npm run build --workspace scada-production-ui` builds `dist`.

## Open questions
- **Q-01** @ivu — Defaults chosen by the main session, all [PROPOSED]: stack and versions as the configuration UI, package `scada-production-ui` (SDS-PUI-01).
- **Q-02** @ivu — Static host: container from `nginx:alpine` with `nginx.conf` falling back to `index.html` (SDS-PUI-02, 03). Default: yes.
- **Q-03** @ivu — Runtime config: `/config.json` with `jobServiceUrl`, set per site in the container, dev port 5174 and JobService https://localhost:5103 (SDS-PUI-04, 05). Default: yes.
- **Q-04** @ivu — Shared package: one root workspace, `@scada/ui-shared` as source without a build, only files both UIs use (SDS-PUI-12 to 17). Default: yes.

## Changelog
- 0.3.0 2026-12-25 @ivu — Moulding tab (FDS-PUI-01.6): edited SDS-PUI-07, 25, added 27, 28, 29.
- 0.2.0 2026-12-25 @ivu — Tag watch tab (FDS-PUI-01.5, 01.3 struck): edited SDS-PUI-07, 11, 18, 20, added 25, 26.
- 0.1.0 2026-12-24 @ivu — Initial draft from production-ui.fds.md 0.1.0 and ADR-0008.
