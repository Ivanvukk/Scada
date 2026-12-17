# ADR-0003: React configuration UI, served by ManagementService

- **Status:** Accepted
- **Date:** 2026-12-17
- **Decided by:** @ivu
- **Applies to:** the configuration UI of `Scada.ManagementService`. Operator screens: see *Scope*.

## Context

The configuration URS ([configuration.urs.md](../requirements/configuration.urs.md)) states what the Process engineer must be able to do with devices and tags, and that the system shows errors to the Process engineer (for example URS-CFG-03). ManagementService offers this today only as an HTTPS interface with JSON content ([device-configuration.fds.md](../../src/Scada.ManagementService/docs/specs/device-configuration.fds.md)). It has no screens, and no UI technology had been chosen.

The options considered were:

- **React:** a separate single-page application that calls the existing HTTPS interface.
- **Blazor:** the UI stays in .NET and C#.

## Decision

1. The configuration UI is a **React** single-page application.
2. It covers **configuration only**: the Process engineer's screens for devices and tags. Operator screens (live values, alarms) are a separate client, decided later.
3. The built static files are **served by ManagementService**. That keeps one container and one address, and the UI calls the configuration interface on the same origin, so no CORS is needed.
4. The **first version** has lists and forms to create, read, update, and delete devices and tags, matching the current configuration interface. It has **no login**, because the interface has none yet (login and roles are out of scope in the device-configuration FDS).

## Scope

This ADR decides the technology and hosting of the configuration UI only. The operator client (system URS term *Operator client*, URS-SYS-24) is not decided here.

## Consequences

- A JavaScript build (Node.js and a package manager) joins the .NET build in CI and in the ManagementService image.
- The UI uses only the configuration interface. Any new screen that needs a new operation first gets that operation in the ManagementService FDS and SDS.
- Login has to be added to the interface and to the UI together, as a later feature.
- Still open, for the UI's SDS: language (JavaScript or TypeScript), build tool, component library, test tools, and where the UI source lives in the repository.
