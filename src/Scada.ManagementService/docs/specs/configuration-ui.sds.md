---
title: Configuration UI
level: SDS
area: UI
project: Scada.ManagementService
parents: [configuration-ui.fds.md]
status: Draft
owner: "@ivu"
version: 0.4.0
last_updated: 2026-12-17
---

# Configuration UI — Software Design

The configuration UI [PROPOSED] is a React single-page application in TypeScript ([ADR-0003](../../../../docs/adr/0003-configuration-ui-react.md)), built to static files that `Scada.ManagementService` serves, and it calls only the HTTP paths of [device-configuration.sds.md](device-configuration.sds.md). Names below are relative to the UI source folder.

## Design

### Hosting
- **SDS-UI-01** (FDS-UI-01.1, 01.2) [PROPOSED] `Program.cs` shall call `UseDefaultFiles` and `UseStaticFiles` to serve the built files from `wwwroot` on the existing HTTPS endpoint, with no authentication added.
- **SDS-UI-02** (FDS-UI-01.1) [PROPOSED] `Program.cs` shall call `MapFallbackToFile("index.html")` for paths that do not start with `api/`, so a reload of a client route loads the application.
- **SDS-UI-03** (FDS-UI-01.3) [PROPOSED] The build shall target current evergreen browsers with the default target of the build tool and add no polyfills.
- **SDS-UI-04** (FDS-UI-01.4) [PROPOSED] Module `texts.ts` shall hold every text shown by the application in English, so no component contains a literal text.

### API client
- **SDS-UI-05** (FDS-UI-01.1, 02.1, 02.2, 03.2, 03.4, 04.1) [PROPOSED] Module `api/devicesApi.ts` shall call `GET /api/devices`, `GET /api/devices/{deviceId}`, `POST /api/devices`, `PUT /api/devices/{deviceId}`, and `DELETE /api/devices/{deviceId}` with relative URLs.
- **SDS-UI-06** (FDS-UI-05.1, 05.3, 05.7, 06.2, 06.4, 07.1) [PROPOSED] Module `api/tagsApi.ts` shall call `GET /api/tags`, `GET /api/devices/{deviceId}/tags`, `GET /api/tags/{tagId}`, `POST /api/devices/{deviceId}/tags`, `PUT /api/tags/{tagId}`, and `DELETE /api/tags/{tagId}`.
- **SDS-UI-07** (FDS-UI-02.2, 05.3) [PROPOSED] Module `api/types.ts` shall declare `DeviceDto` and `TagDto` with the property names of the interface, with enums as numbers and `settings` as a string.
- **SDS-UI-08** (FDS-UI-10.1, 10.3, 11.1, 11.2) [PROPOSED] Every API function shall return a result of kind `ok`, `notFound`, `configurationErrors`, `invalid`, `unreachable`, or `serverError`, and never throw for an HTTP status.
- **SDS-UI-09** (FDS-UI-02.3, 04.2, 05.4, 06.6, 07.2) [PROPOSED] The client shall map status `404` to `notFound`.
- **SDS-UI-10** (FDS-UI-10.1, 10.2) [PROPOSED] The client shall map status `422` to `configurationErrors`, read from the `errors` member of the `ValidationProblemDetails` body as item names with messages.
- **SDS-UI-11** (FDS-UI-10.3) [PROPOSED] The client shall map status `400` to `invalid`.
- **SDS-UI-12** (FDS-UI-11.1) [PROPOSED] The client shall map a rejected `fetch` call, which means no response, to `unreachable`.
- **SDS-UI-56** (FDS-UI-11.2, 11.3) [PROPOSED] The client shall map a status from `500` to `599`, and any other status that no other line maps, to `serverError`.
- **SDS-UI-13** (FDS-UI-02.4, 05.5) [PROPOSED] Module `api/enums.ts` shall map each integer value of `DeviceType` to its name, mirroring the enum of `Scada.Domain`.

### Device screens
- **SDS-UI-14** (FDS-UI-02.1, 02.4) [PROPOSED] Component `DeviceListPage` shall load `GET /api/devices` and show each device with name, device type name, and enabled flag in a Fluent `DataGrid`.
- **SDS-UI-15** (FDS-UI-02.5) [PROPOSED] `DeviceListPage` shall sort the loaded devices in the browser by name with an ordinal comparison, as the interface returns them unsorted.
- **SDS-UI-16** (FDS-UI-02.6) [PROPOSED] `DeviceListPage` shall show 100 devices per page in the browser with Fluent `Button` controls for previous and next, as the interface offers no paging.
- **SDS-UI-17** (FDS-UI-02.7) [PROPOSED] `DeviceListPage` shall show the text "no device is stored" if the interface returns an empty list.
- **SDS-UI-18** (FDS-UI-02.2, 02.3) [PROPOSED] Component `DeviceDetailPage` on route `/devices/:deviceId` shall show every item of the device, or the text that the device does not exist on `notFound`.
- **SDS-UI-19** (FDS-UI-03.1, 08.1) [PROPOSED] Component `DeviceForm` on route `/devices/new` shall offer a Fluent `Field` with `Input` for every device item, including a Fluent `Checkbox` for `isEnabled`.
- **SDS-UI-20** (FDS-UI-03.2) [PROPOSED] `DeviceForm` shall navigate to `DeviceDetailPage` with the `DeviceDto` of the `201` response after the interface accepts a new device.
- **SDS-UI-21** (FDS-UI-03.3) [PROPOSED] `DeviceForm` on route `/devices/:deviceId/edit` shall fill every input from `GET /api/devices/{deviceId}`.
- **SDS-UI-22** (FDS-UI-03.4) [PROPOSED] `DeviceForm` shall send `PUT /api/devices/{deviceId}` and show the returned `DeviceDto` in `DeviceDetailPage` after the interface accepts the change.
- **SDS-UI-23** (FDS-UI-08.2) [PROPOSED] `DeviceForm` shall send every item of the loaded `DeviceDto` in the `PUT` body, so a change of `isEnabled` alone leaves all other items as stored.
- **SDS-UI-24** (FDS-UI-04.1, 04.3) [PROPOSED] After the Process engineer confirms in component `ConfirmDialog`, built on the Fluent `Dialog` and naming the device, `DeviceListPage` shall send `DELETE` and reload the list.
- **SDS-UI-25** (FDS-UI-04.2) [PROPOSED] `DeviceListPage` shall show the text that the device does not exist if the delete result is `notFound`.

### Tag screens
- **SDS-UI-26** (FDS-UI-05.1, 05.2) [PROPOSED] Component `TagListPage` shall load `GET /api/tags` and show each tag with name and enabled flag in a Fluent `DataGrid`, including tags of deleted devices.
- **SDS-UI-27** (FDS-UI-05.5, 05.6) [PROPOSED] `TagListPage` shall look up the device name of each tag in `GET /api/devices` and show "device deleted" if no device has the `deviceId`.
- **SDS-UI-28** (FDS-UI-05.7) [PROPOSED] `TagListPage` shall offer a Fluent `Dropdown` as device selector and then load `GET /api/devices/{deviceId}/tags` in place of `GET /api/tags`.
- **SDS-UI-29** (FDS-UI-05.8) [PROPOSED] `TagListPage` shall sort the loaded tags in the browser by name with an ordinal comparison.
- **SDS-UI-30** (FDS-UI-05.9) [PROPOSED] `TagListPage` shall show 100 tags per page in the browser with Fluent `Button` controls for previous and next.
- **SDS-UI-31** (FDS-UI-05.10) [PROPOSED] `TagListPage` shall show the text "no tag is stored" if the interface returns an empty list.
- **SDS-UI-32** (FDS-UI-05.3, 05.4) [PROPOSED] Component `TagDetailPage` on route `/tags/:tagId` shall show every item of the tag, or the text that the tag does not exist on `notFound`.
- **SDS-UI-33** (FDS-UI-06.1, 06.5, 09.1) [PROPOSED] Component `TagForm` on route `/tags/new` shall offer a Fluent `Field` with `Input` for every tag item, a `Dropdown` as device selector, and a `Checkbox` for `isEnabled`.
- **SDS-UI-34** (FDS-UI-06.2) [PROPOSED] `TagForm` shall send `POST /api/devices/{deviceId}/tags` with the selected device and show the returned `TagDto` after the interface accepts it.
- **SDS-UI-35** (FDS-UI-06.3, 06.5) [PROPOSED] `TagForm` on route `/tags/:tagId/edit` shall fill every input from `GET /api/tags/{tagId}`, with the device selector set to the stored `deviceId`.
- **SDS-UI-36** (FDS-UI-06.4, 09.2) [PROPOSED] `TagForm` shall send every item of the loaded `TagDto`, with `deviceId`, in `PUT /api/tags/{tagId}` and show the returned `TagDto` after acceptance.
- **SDS-UI-37** (FDS-UI-06.6) [PROPOSED] `TagForm` shall show the text that the device does not exist if the create result is `notFound`.
- **SDS-UI-38** (FDS-UI-07.1, 07.4) [PROPOSED] After the Process engineer confirms in `ConfirmDialog`, which names the tag, `TagListPage` shall send `DELETE /api/tags/{tagId}` and reload the list.
- **SDS-UI-39** (FDS-UI-07.2) [PROPOSED] `TagListPage` shall show the text that the tag does not exist if the delete result is `notFound`.
- **SDS-UI-40** (FDS-UI-07.3) [PROPOSED] A device delete in `DeviceListPage` shall send no tag request, so `TagListPage` keeps showing the tags from `GET /api/tags`.

### Errors
- **SDS-UI-41** (FDS-UI-10.1) [PROPOSED] Component `ErrorSummary` shall list every message of a `configurationErrors` result above the form in a Fluent `MessageBar` of intent `error`.
- **SDS-UI-42** (FDS-UI-10.2) [PROPOSED] Component `FieldError` shall show the messages of an item name as the `validationMessage` of the Fluent `Field` whose name equals that item name.
- **SDS-UI-43** (FDS-UI-10.3) [PROPOSED] `DeviceForm` and `TagForm` shall show the text that the request is invalid on an `invalid` result.
- **SDS-UI-44** (FDS-UI-10.5) [PROPOSED] `DeviceForm` and `TagForm` shall keep their input state unchanged after a `configurationErrors` or `invalid` result.
- **SDS-UI-45** (FDS-UI-10.6) [PROPOSED] `DeviceForm` and `TagForm` shall show only the messages of the result, without validation of their own.
- **SDS-UI-46** (FDS-UI-11.1) [PROPOSED] Component `UnreachableBanner`, a Fluent `MessageBar`, shall show the text that the configuration cannot be reached on any `unreachable` result of any screen.
- **SDS-UI-57** (FDS-UI-11.2, 11.3) [PROPOSED] Every screen shall show a Fluent `Toast` of intent `error` with the text that the request failed on a `serverError` result.
- **SDS-UI-58** (FDS-UI-11.2) [PROPOSED] The application root shall hold one Fluent `Toaster` that shows the toasts of SDS-UI-57.

### Build and delivery
- **SDS-UI-47** (FDS-UI-01.1) [PROPOSED] The UI source shall live in `src/Scada.ManagementService/ui` and build to `src/Scada.ManagementService/wwwroot`.
- **SDS-UI-48** (FDS-UI-01.1) [PROPOSED] A target in `Scada.ManagementService.csproj` shall run `npm ci` and `npm run build` before `dotnet publish`, so the image holds the built files.
- **SDS-UI-55** (FDS-UI-01.1) [PROPOSED] The CI workflow shall install Node 22 LTS before the .NET build.
- **SDS-UI-49** (FDS-UI-01.1) [PROPOSED] The UI shall use Vite with `@vitejs/plugin-react` and the TypeScript compiler in `strict` mode.
- **SDS-UI-50** (FDS-UI-01.1) [PROPOSED] The UI shall use React Router for the routes of the screens above.
- **SDS-UI-51** (FDS-UI-01.1) [PROPOSED] The UI shall use Fluent UI React v9 (`@fluentui/react-components`) for all components and no other component library.
- **SDS-UI-52** (FDS-UI-01.5) [PROPOSED] Module `theme.ts` shall build the single Fluent theme from theme tokens with a neutral gray brand ramp, for the industrial look.
- **SDS-UI-53** (FDS-UI-01.5) [PROPOSED] Components shall take every color from the theme, which uses color only for states such as errors, through the Fluent status tokens.
- **SDS-UI-54** (FDS-UI-01.5) [PROPOSED] The application root shall wrap all routes in one Fluent `FluentProvider` that receives the theme of `theme.ts`.

## Notes

Tests [PROPOSED]: component and unit tests in the UI folder run with Vitest and React Testing Library, with `fetch` replaced by a test double. Each test title begins with the ID it covers, for example `it("FDS-UI-02.5 sorts devices by name", …)`. xUnit traits do not apply to them.

Result type of the API client (SDS-UI-08):

```ts
type ApiResult<T> =
  | { kind: "ok"; value: T }
  | { kind: "notFound" }
  | { kind: "configurationErrors"; errors: Record<string, string[]> }
  | { kind: "invalid" }
  | { kind: "unreachable" }
  | { kind: "serverError" };
```

## Open questions
- ~~**Q-01**~~ Resolved 2026-12-17 (owner): Vite.
- ~~**Q-02**~~ Resolved 2026-12-17 (owner): Fluent UI React v9 with one gray theme, not plain CSS.
- ~~**Q-03**~~ Resolved 2026-12-17 (owner): Vitest and React Testing Library.
- ~~**Q-04**~~ Resolved 2026-12-17 (owner): React Router.
- ~~**Q-05**~~ Resolved 2026-12-17 (owner): folder `ui` inside `Scada.ManagementService`, building to `wwwroot`.
- ~~**Q-06**~~ Resolved 2026-12-17 (owner): MSBuild target runs `npm ci` and `npm run build` in `dotnet publish`, CI installs Node 22 LTS.
- ~~**Q-07**~~ Resolved 2026-12-17 (owner): UI test titles start with the requirement ID, and `tools/spec-trace.py` scans them.
- ~~**Q-08**~~ Resolved 2026-12-17 (owner): yes, FDS-UI-01.5. Was: Shall the FDS state the visual style (neutral grays, color only for states)? Default: no, it stays an SDS design choice (SDS-UI-52, 53).

## Changelog
- 0.1.0 2026-12-17 @ivu — First draft: SDS-UI-01 to 51 in five groups, Q-01 to Q-07.
- 0.2.0 2026-12-17 @ivu — Owner decisions: Fluent UI React v9 with gray theme (SDS-UI-51 to 54), Q-01 to Q-07 resolved, Fluent components named in SDS-UI-14, 16, 19, 24, 26, 28, 30, 33, 41, 42, 46, Q-08 added, CI Node install split from 48 into 55.
- 0.3.0 2026-12-17 @ivu — Q-08 resolved: SDS-UI-52 to 54 implement FDS-UI-01.5. Owner kept fixed sorting by name (15, 29) and accepted own paging code beside `DataGrid` (16, 30).
- 0.4.0 2026-12-17 @ivu — Owner decisions on risks: server error and any other unmapped status as a toast (08 amended, 56 to 58, FDS-UI-11.2, 11.3), no build check of the enum copy in `api/enums.ts` (13), no paging on the server.
