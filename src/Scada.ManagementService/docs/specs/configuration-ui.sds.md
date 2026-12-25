---
title: Configuration UI
level: SDS
area: UI
project: Scada.ManagementService
parents: [configuration-ui.fds.md]
status: Draft
owner: "@ivu"
version: 0.20.0
last_updated: 2026-12-24
---

# Configuration UI — Software Design

The configuration UI [PROPOSED] is a React single-page application in TypeScript ([ADR-0003](../../../../docs/adr/0003-configuration-ui-react.md)), built to static files that `Scada.ManagementService` serves, and it calls only the HTTP paths of [device-configuration.sds.md](device-configuration.sds.md). Names below are relative to the UI source folder. Layout intent: [configuration-ui-layout-guide.md](../../../../docs/configuration-ui-layout-guide.md).

## Design

### Hosting
- **SDS-UI-01** (FDS-UI-01.1, 01.2) [PROPOSED] `Program.cs` shall call `UseDefaultFiles` and `UseStaticFiles` to serve the built files from `wwwroot` on the existing HTTPS endpoint, with no authentication added.
- **SDS-UI-02** (FDS-UI-01.1) [PROPOSED] `Program.cs` shall call `MapFallbackToFile("index.html")` for paths that do not start with `api/`, so a reload of a client route loads the application.
- **SDS-UI-03** (FDS-UI-01.3) [PROPOSED] The build shall target current evergreen browsers with the default target of the build tool and add no polyfills.
- **SDS-UI-04** (FDS-UI-01.4) [PROPOSED] Module `texts.ts` shall hold every text shown by the application in English, so no component contains a literal text.

### API client
- **SDS-UI-05** (FDS-UI-01.1, 02.1, 02.2, 03.2, 03.4, 04.1) [PROPOSED] Module `api/devicesApi.ts` shall call `GET /api/devices`, `GET /api/devices/{deviceId}`, `POST /api/devices`, `PUT /api/devices/{deviceId}`, and `DELETE /api/devices/{deviceId}` with relative URLs.
- **SDS-UI-06** (FDS-UI-05.1, 05.3, 05.7, 06.2, 06.4, 07.1) [PROPOSED] Module `api/tagsApi.ts` shall call `GET /api/tags`, `GET /api/devices/{deviceId}/tags`, `GET /api/tags/{tagId}`, `POST /api/devices/{deviceId}/tags`, `POST /api/tags`, `PUT /api/tags/{tagId}`, and `DELETE /api/tags/{tagId}`.
- **SDS-UI-07** (FDS-UI-02.2, 05.3) [PROPOSED] Module `api/types.ts` shall declare `DeviceDto` and `TagDto` with the property names of the interface, with enums as numbers and `settings` as a string.
- **SDS-UI-08** (FDS-UI-10.1, 10.3, 11.1, 11.2) [PROPOSED] Every API function shall return a result of kind `ok`, `notFound`, `configurationErrors`, `invalid`, `unreachable`, or `serverError`, and never throw for an HTTP status.
- **SDS-UI-09** (FDS-UI-02.3, 04.2, 05.4, 06.6, 06.8, 07.2) [PROPOSED] The client shall map status `404` to `notFound`.
- **SDS-UI-10** (FDS-UI-10.1, 10.2) [PROPOSED] The client shall map status `422` to `configurationErrors`, read from the `errors` member of the `ValidationProblemDetails` body as item names with messages.
- **SDS-UI-11** (FDS-UI-10.3) [PROPOSED] The client shall map status `400` to `invalid`.
- **SDS-UI-12** (FDS-UI-11.1) [PROPOSED] The client shall map a rejected `fetch` call, which means no response, to `unreachable`.
- **SDS-UI-56** (FDS-UI-11.2, 11.3) [PROPOSED] The client shall map a status from `500` to `599`, and any other status that no other line maps, to `serverError`.
- **SDS-UI-13** (FDS-UI-02.4, 05.5) [PROPOSED] Module `api/enums.ts` shall map each integer value of `DeviceType` to its name, mirroring the enum of `Scada.Domain`.
- **SDS-UI-127** (FDS-UI-02.2, 03.3, 05.1, 05.3, 05.5, 05.7, 06.3, 06.5) Hook `useApiLoad(fetcher, deps)` in `@scada/ui-shared` shall return `{ result, reload }`, fetch on each `deps` change unless the fetcher returns `undefined`, and drop responses after a newer request or unmount.

### Device screens
- **SDS-UI-14** (FDS-UI-02.1, 02.4) [PROPOSED] Component `DeviceListPage` shall load `GET /api/devices` and show each device with name, device type name, and enabled flag as "Yes" or "No" in a Fluent `DataGrid`.
- **SDS-UI-15** (FDS-UI-02.5) [PROPOSED] `DeviceListPage` shall sort the loaded devices in the browser by name with an ordinal comparison, as the interface returns them unsorted.
- **SDS-UI-16** (FDS-UI-02.6) [PROPOSED] `DeviceListPage` shall show 100 devices per page in the browser with Fluent `Button` controls for previous and next, as the interface offers no paging.
- **SDS-UI-17** (FDS-UI-02.7) [PROPOSED] `DeviceListPage` shall show the text "no device is stored" if the interface returns an empty list.
- **SDS-UI-18** (FDS-UI-02.2, 02.3) [PROPOSED] Component `DeviceDetailPage` on route `/devices/:deviceId` shall show every item of the device in the grid of SDS-UI-89, or the text that the device does not exist on `notFound`.
- **SDS-UI-19** (FDS-UI-03.1, 08.1) [PROPOSED] Component `DeviceForm` on route `/devices/new` shall offer a Fluent `Field` for every device item, with the controls of SDS-UI-79 to 85, including a Fluent `Switch` for `isEnabled`.
- **SDS-UI-20** (FDS-UI-03.2) [PROPOSED] `DeviceForm` shall navigate to `DeviceDetailPage` with the `DeviceDto` of the `201` response after the interface accepts a new device.
- **SDS-UI-21** (FDS-UI-03.3) [PROPOSED] `DeviceForm` on route `/devices/:deviceId/edit` shall fill every control from `GET /api/devices/{deviceId}`.
- **SDS-UI-22** (FDS-UI-03.4) [PROPOSED] `DeviceForm` shall send `PUT /api/devices/{deviceId}` and show the returned `DeviceDto` in `DeviceDetailPage` after the interface accepts the change.
- **SDS-UI-23** (FDS-UI-08.2) [PROPOSED] `DeviceForm` shall send every item of the loaded `DeviceDto` in the `PUT` body, so a change of `isEnabled` alone leaves all other items as stored.
- **SDS-UI-24** (FDS-UI-04.1, 04.3) [PROPOSED] After the Process engineer confirms in component `ConfirmDialog`, built on the Fluent `Dialog` and naming the device, `DeviceListPage` shall send `DELETE` and reload the list.
- **SDS-UI-25** (FDS-UI-04.2) [PROPOSED] `DeviceListPage` shall show the text that the device does not exist if the delete result is `notFound`.

### Application shell
- **SDS-UI-59** (FDS-UI-01.1) [PROPOSED] Component `AppShell` shall be a React Router layout route around all screens, rendering a header bar and an `<Outlet />` below it.
- **SDS-UI-60** (FDS-UI-01.4) [PROPOSED] The header bar of `AppShell` shall show `texts.appTitle` on the left and a Fluent `TabList` with the tabs "Devices" and "Tags".
- **SDS-UI-61** (FDS-UI-01.1) [PROPOSED] `AppShell` shall select the tab "Devices" for paths under `/devices` and "Tags" for paths under `/tags`.
- **SDS-UI-62** (FDS-UI-01.6) [PROPOSED] When the Process engineer selects a tab, `AppShell` shall navigate to `/devices` or `/tags`.
- **SDS-UI-63** (FDS-UI-01.5) [PROPOSED] The header bar shall use the neutral background tokens of the gray theme with a bottom border of `colorNeutralStroke2`.
- **SDS-UI-64** (FDS-UI-01.5) [PROPOSED] The content area of `AppShell` shall be left-aligned with a maximum width of 1200 px and padding of `spacingVerticalXXL` and `spacingHorizontalXXL`.
- **SDS-UI-65** (FDS-UI-01.7) [PROPOSED] The route `/` shall render `<Navigate to="/devices" replace />`.
- **SDS-UI-92** (FDS-UI-01.5) [PROPOSED] Components shall take styles only from `makeStyles` and Fluent `tokens`, with no `.css` file, no inline `style`, and no literal color.

### Page header and spacing
- **SDS-UI-66** (FDS-UI-01.5) [PROPOSED] Component `PageHeader({ title, actions })` of `@scada/ui-shared` shall render one row with the title as `Title2` in an `h1` on the left and the actions on the right.
- **SDS-UI-67** (FDS-UI-01.5) [PROPOSED] Every page shall stack page header, messages, content, and pager in one column with a gap of `spacingVerticalL`.
- **SDS-UI-68** (FDS-UI-02.1) [PROPOSED] `DeviceListPage` shall give `PageHeader` the title "Devices" and the primary action "New device".
- **SDS-UI-69** (FDS-UI-02.2) [PROPOSED] `DeviceDetailPage` shall give `PageHeader` the device name as title and the actions "Edit" (primary) and "Back to devices".
- **SDS-UI-103** (FDS-UI-05.1) [PROPOSED] `TagListPage` shall give `PageHeader` the title "Tags" and the primary action "New tag" that goes to `/tags/new`.
- **SDS-UI-104** (FDS-UI-05.3) [PROPOSED] `TagDetailPage` shall give `PageHeader` the tag name as title and the actions "Edit" (primary, to `/tags/:tagId/edit`) and "Back to tags".
- **SDS-UI-70** (FDS-UI-03.1) [PROPOSED] `DeviceForm` shall give `PageHeader` the title "New device" or "Edit device" and no actions.

### Device type picker
- **SDS-UI-71** (FDS-UI-03.1) [PROPOSED] Component `DeviceTypePicker` shall be a Fluent `Dialog` titled "Choose a device type" with a grid of Fluent `Card` controls, one per entry of `deviceTypeNames`.
- **SDS-UI-72** (FDS-UI-03.1) [PROPOSED] The card grid shall use a `makeStyles` CSS grid of `repeat(auto-fill, minmax(…))`, so it shows 3 columns where the width allows.
- **SDS-UI-73** (FDS-UI-03.1) [PROPOSED] Each card shall show the type name as `Subtitle2` and its line from `texts.deviceTypeDescriptions`.
- **SDS-UI-74** (FDS-UI-03.1) [PROPOSED] When the Process engineer selects a card, `DeviceTypePicker` shall close and return the type number.
- **SDS-UI-75** (FDS-UI-03.1) [PROPOSED] When the Process engineer selects "Cancel", `DeviceTypePicker` shall close without a choice.
- **SDS-UI-76** (FDS-UI-03.1) [PROPOSED] When the Process engineer selects "New device", `DeviceListPage` shall open `DeviceTypePicker` and navigate to `/devices/new?type=<n>` on a choice, or stay on the list on Cancel.
- **SDS-UI-77** (FDS-UI-03.1, 03.3) [PROPOSED] `DeviceForm` shall show the chosen device type name as text with a "Change" button that opens `DeviceTypePicker`, also on edit.
- **SDS-UI-78** (FDS-UI-03.1, 10.6) [PROPOSED] If `/devices/new` has no valid `type`, then `DeviceForm` shall show "No device type chosen" with a "Choose" button and still send the form.

### Device form layout
- **SDS-UI-79** (FDS-UI-03.1) [PROPOSED] `DeviceForm` shall lay out its fields in one column of at most 640 px with a gap of `spacingVerticalM`, using `Input` for name, description, and credential ID.
- **SDS-UI-80** (FDS-UI-08.1) [PROPOSED] `DeviceForm` shall offer `isEnabled` as a Fluent `Switch`.
- **SDS-UI-81** (FDS-UI-03.1) [PROPOSED] `DeviceForm` shall offer the reconnect period as `Input type="number"` labelled "Reconnect period (ms)".
- **SDS-UI-82** (FDS-UI-03.1) [PROPOSED] `DeviceForm` shall offer authentication as a Fluent `Dropdown` of the names in `deviceAuthenticationNames` and send the number.
- **SDS-UI-83** (FDS-UI-02.4, 03.1) [PROPOSED] Module `api/enums.ts` shall map each authentication value of the device to its name in `deviceAuthenticationNames`: 0 None, 1 UserName, 2 Certificate.
- **SDS-UI-84** (FDS-UI-03.1, 03.11) [PROPOSED] For a device type without a settings form, or unreadable stored settings, `DeviceForm` shall offer the settings as a Fluent `Textarea` of 8 rows with vertical resize and `fontFamilyMonospace`.
- **SDS-UI-85** (FDS-UI-03.1) [PROPOSED] `DeviceForm` shall show the buttons "Save" (primary) and "Cancel" left-aligned at the bottom of the form.
- **SDS-UI-86** (FDS-UI-03.5) [PROPOSED] When the Process engineer selects "Cancel", `DeviceForm` shall go to `DeviceDetailPage` on edit or to `DeviceListPage` on new, and send no request.
- **SDS-UI-93** (FDS-UI-03.6) [PROPOSED] Module `api/defaultSettings.ts` shall map each `DeviceType` number to its default settings JSON, mirroring the defaults of the settings class of that type, with `{}` for a type without one.
- **SDS-UI-94** (FDS-UI-03.6) [PROPOSED] When the Process engineer chooses a device type on `/devices/new`, `DeviceForm` shall fill the settings with the indented default JSON of that type, unless the Process engineer has edited the settings.
- **SDS-UI-95** (FDS-UI-03.7) [PROPOSED] While the device type is OpcUa, `DeviceForm` shall show component `OpcUaSettingsForm` in place of the settings `Textarea`.
- **SDS-UI-96** (FDS-UI-03.7) [PROPOSED] `OpcUaSettingsForm` shall offer the settings items with the controls listed in section 6 of the layout guide, in that order.
- **SDS-UI-97** (FDS-UI-03.8) [PROPOSED] `OpcUaSettingsForm` shall label each control with a Fluent `InfoLabel` whose popup shows `texts.settingsHelp` of that item: explanation, allowed values, unit, and default.
- **SDS-UI-98** (FDS-UI-03.7, 03.6) [PROPOSED] On `/devices/new`, `OpcUaSettingsForm` shall start from the OpcUa entry of `defaultSettings`.
- **SDS-UI-99** (FDS-UI-03.9) [PROPOSED] On edit, `OpcUaSettingsForm` shall show an item missing from the stored JSON as an empty control with the placeholder or option "Default (<value>)", and omit it when saving unless set.
- **SDS-UI-100** (FDS-UI-03.10) [PROPOSED] `OpcUaSettingsForm` shall write the stored JSON properties that it does not offer as controls unchanged into the saved settings.
- **SDS-UI-101** (FDS-UI-03.11) [PROPOSED] If the stored settings do not parse as a JSON object, then `DeviceForm` shall show the `Textarea` of SDS-UI-84 with the stored text instead of `OpcUaSettingsForm`.
- **SDS-UI-102** (FDS-UI-03.7) [PROPOSED] `DeviceForm` shall send the settings of `OpcUaSettingsForm` as JSON indented by 2 spaces in the `settings` string.

### Readable values
- **SDS-UI-87** (FDS-UI-02.1) [PROPOSED] `DeviceListPage` shall show the enabled flag as "Yes" or "No".
- **SDS-UI-88** (FDS-UI-02.4) [PROPOSED] `DeviceDetailPage` shall show the device type and authentication by name, and the enabled flag as "Yes" or "No".
- **SDS-UI-89** (FDS-UI-02.2) [PROPOSED] `DeviceDetailPage` shall show label and value in a two-column `makeStyles` grid with the labels in `Text weight="semibold"`.
- **SDS-UI-90** (FDS-UI-02.2, 03.11) `DeviceDetailPage` shall show the raw settings text in a monospace block that keeps line breaks, only if the device type is not `OpcUa` or the settings text is not a JSON object.
- **SDS-UI-136** (FDS-UI-02.8) `DeviceDetailPage` shall show each settings item in the grid of SDS-UI-89 with its label from `texts.settingsItems` and its value text from `nameOf` of `OpcUaSettingsForm.tsx`.
- ~~**SDS-UI-137** (FDS-UI-02.8) `OpcUaSettingsForm.tsx` shall export `nameOf`, so `DeviceDetailPage` shows a missing item as `texts.settingsNotSet` without a copy of the choice data.~~ Replaced by SDS-UI-139 (owner decision 2026-12-21, tester finding).
- **SDS-UI-139** (FDS-UI-02.8) `DeviceDetailPage` shall show a settings item missing from the stored JSON as "Default (<value>)", the text of SDS-UI-99.

- **SDS-UI-105** (FDS-UI-05.1) [PROPOSED] `TagListPage` shall show the enabled flag as "Yes" or "No".
- **SDS-UI-106** (FDS-UI-05.3) [PROPOSED] `TagDetailPage` shall show the tag type, data access, and data type by name, and the enabled flag as "Yes" or "No".
- **SDS-UI-107** (FDS-UI-05.5, 05.14) [PROPOSED] `TagDetailPage` shall show the device name, looked up in `GET /api/devices`, in place of the device ID, or "Device deleted" if absent.
- **SDS-UI-121** (FDS-UI-05.16) [PROPOSED] `TagDetailPage` shall show "No device" in place of the device name if `deviceId` is null, without a lookup in `GET /api/devices`.
- **SDS-UI-108** (FDS-UI-05.3) [PROPOSED] `TagDetailPage` shall show label and value in the grid of SDS-UI-89, with the labels from `texts.tagItems`, such as "Scan rate (ms)".

### Tag screens
- **SDS-UI-26** (FDS-UI-05.1, 05.2) [PROPOSED] Component `TagListPage` shall load `GET /api/tags` and show each tag with name and enabled flag in a Fluent `DataGrid`, including tags of deleted devices.
- **SDS-UI-27** (FDS-UI-05.5, 05.14) [PROPOSED] `TagListPage` shall look up the device name of each tag with a `deviceId` in `GET /api/devices` and show "Device deleted" if no device has it.
- **SDS-UI-122** (FDS-UI-05.15) [PROPOSED] `TagListPage` shall show "No device" in place of the device name of each tag whose `deviceId` is null.
- ~~**SDS-UI-28**~~ Struck 2026-12-21: selector gets a "No device" option, replaced by SDS-UI-131 and SDS-UI-132.
- **SDS-UI-131** (FDS-UI-05.7, 05.13) `TagListPage` shall offer a Fluent `Dropdown` as device selector with "All devices" as first and default option, then "No device", then the devices.
- **SDS-UI-132** (FDS-UI-05.7, 05.13) `TagListPage` shall load `GET /api/tags` for "All devices", the same tags filtered in the browser to a `deviceId` of null for "No device", and `GET /api/devices/{deviceId}/tags` for a device.
- **SDS-UI-29** (FDS-UI-05.8) [PROPOSED] `TagListPage` shall sort the loaded tags in the browser by name with an ordinal comparison.
- **SDS-UI-30** (FDS-UI-05.9) [PROPOSED] `TagListPage` shall show 100 tags per page in the browser with Fluent `Button` controls for previous and next.
- **SDS-UI-31** (FDS-UI-05.10) [PROPOSED] `TagListPage` shall show the text "no tag is stored" if the interface returns an empty list.
- **SDS-UI-32** (FDS-UI-05.3, 05.4) [PROPOSED] Component `TagDetailPage` on route `/tags/:tagId` shall show every item of the tag, or the text that the tag does not exist on `notFound`.
- ~~**SDS-UI-33**~~ Struck 2026-12-20: tag type, data access, and data type are Dropdowns, replaced by SDS-UI-113.
- **SDS-UI-34** (FDS-UI-06.2) [PROPOSED] `TagForm` shall send `POST /api/devices/{deviceId}/tags` with the selected device and show the returned `TagDto` after the interface accepts it.
- **SDS-UI-35** (FDS-UI-06.3, 06.5) [PROPOSED] `TagForm` on route `/tags/:tagId/edit` shall fill every input from `GET /api/tags/{tagId}`, with the device selector set to the stored `deviceId`.
- **SDS-UI-36** (FDS-UI-06.4, 09.2) [PROPOSED] `TagForm` shall send every item of the loaded `TagDto`, with `deviceId`, in `PUT /api/tags/{tagId}` and show the returned `TagDto` after acceptance.
- **SDS-UI-37** (FDS-UI-06.6) [PROPOSED] `TagForm` shall show the text that the device does not exist if the create result is `notFound`.
- **SDS-UI-110** (FDS-UI-06.1) [PROPOSED] Module `api/enums.ts` shall map each value of `TagType` to its name in `tagTypeNames`: 0 Input, 1 Output, 2 Calculated, 3 Virtual.
- **SDS-UI-111** (FDS-UI-06.1) [PROPOSED] Module `api/enums.ts` shall map each value of `DataAccess` to its name in `dataAccessNames`: 0 ReadOnly, 1 WriteOnly, 2 ReadWrite.
- **SDS-UI-112** (FDS-UI-06.1) Module `api/enums.ts` shall map each value of `DataType` of `Scada.Domain` to its name in `dataTypeNames`, from 0 Boolean to 11 UInt64.
- ~~**SDS-UI-113**~~ Struck 2026-12-21: `isEnabled` is a `Switch` and numbers are number inputs, replaced by SDS-UI-133 and SDS-UI-134.
- **SDS-UI-133** (FDS-UI-06.1, 06.5, 09.1) Component `TagForm` on route `/tags/new` shall offer a `Field` with `Input` for every text item, a device `Dropdown`, and a Fluent `Switch` for `isEnabled`.
- **SDS-UI-134** (FDS-UI-06.1, 09.1) `TagForm` shall offer raw and scaled minimum and maximum, decimal places, scan rate, and deadband as `Input type="number"`, like the number inputs of `DeviceForm`.
- **SDS-UI-114** (FDS-UI-06.1) [PROPOSED] `TagForm` shall offer tag type, data access, and data type as Fluent `Dropdown`s of the names in `tagTypeNames`, `dataAccessNames`, and `dataTypeNames` and send the number.
- ~~**SDS-UI-115**~~ Struck 2026-12-20: create without device no longer uses the device path, replaced by SDS-UI-123.
- **SDS-UI-123** (FDS-UI-06.9) [PROPOSED] If no device is selected, then `TagForm` shall call `createTagWithoutDevice` of `api/tagsApi.ts`, which sends `POST /api/tags` without `deviceId`.
- **SDS-UI-124** (FDS-UI-06.10, 06.5) [PROPOSED] `TagForm` shall send `deviceId: null` in `PUT /api/tags/{tagId}` if no device is selected.
- **SDS-UI-125** (FDS-UI-06.10, 06.5) [PROPOSED] The device `Dropdown` of `TagForm` shall offer "No device" as its first option, selected for a stored `deviceId` of null.
- **SDS-UI-126** (FDS-UI-05.15, 05.16, 06.9) [PROPOSED] `TagDto.deviceId` in `api/types.ts`, and with it `TagInput.deviceId`, shall be `string | null`.
- **SDS-UI-116** (FDS-UI-06.8) [PROPOSED] `TagForm` shall show `texts.tagNotFound` if `GET /api/tags/{tagId}` or `PUT /api/tags/{tagId}` returns `notFound`.
- **SDS-UI-117** (FDS-UI-06.1) [PROPOSED] `TagForm` shall give `PageHeader` the title "New tag" or "Edit tag" and no actions.
- **SDS-UI-118** (FDS-UI-06.1) [PROPOSED] `TagForm` shall lay out its fields in one column of at most 640 px with a gap of `spacingVerticalM`.
- **SDS-UI-119** (FDS-UI-06.1) [PROPOSED] `TagForm` shall show the buttons "Save" (primary) and "Cancel" left-aligned at the bottom of the form.
- **SDS-UI-120** (FDS-UI-06.2, 06.4, 10.6) [PROPOSED] `TagForm` shall send an empty or unreadable number input as `null` for the interface to report, as `DeviceForm` does.
- **SDS-UI-109** (FDS-UI-06.7) [PROPOSED] When the Process engineer selects "Cancel", `TagForm` shall go to the previous screen and send no request.
- **SDS-UI-38** (FDS-UI-07.1, 07.4) [PROPOSED] After the Process engineer confirms in `ConfirmDialog`, which names the tag, `TagListPage` shall send `DELETE /api/tags/{tagId}` and reload the list.
- **SDS-UI-39** (FDS-UI-07.2) [PROPOSED] `TagListPage` shall show the text that the tag does not exist if the delete result is `notFound`.
- **SDS-UI-40** (FDS-UI-07.3) [PROPOSED] A device delete in `DeviceListPage` shall send no tag request, so `TagListPage` keeps showing the tags from `GET /api/tags` (verified by test only).
- **SDS-UI-128** (FDS-UI-05.1, 05.7, 05.13) `TagListPage` shall load the tags of SDS-UI-26 and SDS-UI-132 with `useApiLoad`, with the selected device or "No device" as a dependency.
- **SDS-UI-135** (FDS-UI-05.14, 05.15, 05.16) `ui/src/texts.ts` shall hold `deviceDeleted` as "Device deleted" and `noDevice` as "No device", used by the tag list, tag detail, and tag form.
- **SDS-UI-129** (FDS-UI-05.5, 06.5) `TagListPage` and `TagForm` shall load `GET /api/devices` for the device names and the device selector with `useApiLoad`.
- **SDS-UI-130** (FDS-UI-02.2, 03.3, 05.3, 06.3) `DeviceForm`, `TagForm`, `DeviceDetailPage`, and `TagDetailPage` shall load their item by id with `useApiLoad`, with the route id as a dependency.

### Machine description
- ~~**SDS-UI-140** (FDS-UI-12.8, 12.10, 12.11) Module `api/machineDescriptionApi.ts` shall call `GET /api/devices/{deviceId}/machine-description` as `getMachineDescription` and `POST /api/devices/{deviceId}/discovery` as `requestDiscovery`.~~ Replaced by SDS-UI-171 (owner decision 2026-12-22: discovery is always automatic).
- **SDS-UI-141** (FDS-UI-12.2, 12.3, 12.4, 12.5, 14.1) Module `api/types.ts` shall declare `MachineDescriptionDto` with `reportTime` and `content`, holding `facets` and `interfaces` with the members of the discovery result of ADR-0002.
- **SDS-UI-142** (FDS-UI-12.1, 12.11) `DeviceDetailPage` shall load `getMachineDescription` with `useApiLoad` and `deviceId` as its only dependency, so it loads when the page opens and again only on `reload`.
- **SDS-UI-143** (FDS-UI-12.1) `DeviceDetailPage` shall show component `MachineDescriptionSection` below `DeviceItems` when the load result is `ok` or the settings JSON of the device holds `interfaceProfile` "Euromap77".
- **SDS-UI-144** (FDS-UI-12.2) `MachineDescriptionSection` shall show `reportTime` with `Date.toLocaleString`, labelled `texts.reportTime`.
- **SDS-UI-145** (FDS-UI-12.3, 12.7) `MachineDescriptionSection` shall show each Interface by name with its identification in the grid of SDS-UI-89, labelled from `texts.identificationItems` or by the member name when no label exists.
- ~~**SDS-UI-146** (FDS-UI-12.4) `MachineDescriptionSection` shall list under each Interface the instance names of `placeholders` and `nestedPlaceholders` by container name.~~ Replaced by SDS-UI-162, 163 (owner decision 2026-12-22, tree).
- **SDS-UI-147** (FDS-UI-12.5) `MachineDescriptionSection` shall list each URI of `content.facets` as text.
- **SDS-UI-148** (FDS-UI-12.6) If the load result is `notFound`, then `MachineDescriptionSection` shall show `texts.noMachineDescription`, being "No Machine description yet".
- ~~**SDS-UI-149** (FDS-UI-12.8) When the Process engineer presses the `Button` "Discover", `MachineDescriptionSection` shall call `requestDiscovery` with the device id.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-UI-150** (FDS-UI-12.9) When `requestDiscovery` returns `ok`, `MachineDescriptionSection` shall show `texts.discoveryRequested`, being "Discovery requested", in a Fluent `MessageBar` of intent `info`.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- **SDS-UI-151** (FDS-UI-12.10) When the Process engineer presses the `Button` "Refresh", `MachineDescriptionSection` shall call the `reload` of the load in SDS-UI-142.

### Automatic discovery setting
- ~~**SDS-UI-152** (FDS-UI-13.1) Module `api/defaultSettings.ts` shall hold `automaticDiscovery: true` in the OpcUa defaults.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-UI-153** (FDS-UI-13.1) `OpcUaSettingsForm` shall offer `automaticDiscovery` as a Fluent `Switch` after `interfaceProfile`, checked from the default while the item is missing, as SDS-UI-96 and SDS-UI-99 do for `autoAcceptUntrustedCertificates`.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-UI-154** (FDS-UI-13.1) `texts.settingsItems` and `texts.settingsHelp` shall hold the label "Automatic discovery" and its help for `automaticDiscovery`, shown by SDS-UI-97.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).

### Reconnect on failed discovery setting
- **SDS-UI-174** (FDS-UI-16.1) Module `api/defaultSettings.ts` shall hold `reconnectOnFailedDiscovery: true` in the OpcUa defaults.
- **SDS-UI-175** (FDS-UI-16.1) `OpcUaSettingsForm` shall offer `reconnectOnFailedDiscovery` as a Fluent `Switch` after `interfaceProfile`, checked from the default while the item is missing, as SDS-UI-96 and SDS-UI-99 do.
- **SDS-UI-176** (FDS-UI-16.1) `texts.settingsItems` and `texts.settingsHelp` shall hold the label "Reconnect on failed discovery" and its help for `reconnectOnFailedDiscovery`, shown by SDS-UI-97.

### Tags from the Machine description
- ~~**SDS-UI-155** (FDS-UI-14.1) `MachineDescriptionSection` shall show the variables of each Interface and component in a Fluent `Table` with name, data type, and a "Create tag" `Button`, grouped by `component`.~~ Replaced by SDS-UI-164 (owner decision 2026-12-22, tree).
- **SDS-UI-156** (FDS-UI-14.2) When the Process engineer presses "Create tag", `MachineDescriptionSection` shall navigate to `/tags/new` with the router state `TagPrefill` of `deviceId`, `name`, `address`, and `dataType`.
- **SDS-UI-157** (FDS-UI-14.2) `TagForm` on `/tags/new` shall fill the device selector, name, address, and data type from the `TagPrefill` of the router state, as `DeviceDetailPage` reads `DeviceState`.
- **SDS-UI-158** (FDS-UI-14.3) `tagPrefillOf` shall join the device name, component, and variable name with `.`, replacing every `/` in the component and variable name by `.`.
- **SDS-UI-159** (FDS-UI-14.4) `tagPrefillOf` shall take as `dataType` the key of `dataTypeNames` equal to the reported data type, Int32 for `Enumeration`, and Json for `Structure` (see Q-11).
- **SDS-UI-160** (FDS-UI-14.5) `TagForm` shall label the address `Field` with an `InfoLabel` whose popup shows `texts.tagAddressHelp`, the browse path syntax of SDS-CMP-23 and SDS-CMP-24.
- **SDS-UI-161** (FDS-UI-14.4) `tagPrefillOf` shall take Json as `dataType` for the reported data type `Array`.

### Machine description tree
- **SDS-UI-162** (FDS-UI-12.4, 12.12, 14.1) `MachineDescriptionSection` shall show each Interface in a Fluent `Tree` whose branches are the `/` segments of each variable's `component`, without the Interface name, then of its `name`.
- **SDS-UI-163** (FDS-UI-12.4, 12.12) `MachineDescriptionSection` shall add a branch at the path of each instance of `placeholders` and `nestedPlaceholders`, so a present instance without listed variables shows.
- **SDS-UI-164** (FDS-UI-14.1, 14.2) Each variable leaf of the `Tree` shall show the last segment of the variable name, its data type, and the "Create tag" `Button` of SDS-UI-156.
- **SDS-UI-165** (FDS-UI-12.13) `MachineDescriptionSection` shall render each `Tree` without `defaultOpenItems`, so every branch starts collapsed.
- **SDS-UI-171** (FDS-UI-12.10, 12.11) Module `api/machineDescriptionApi.ts` shall call `GET /api/devices/{deviceId}/machine-description` as `getMachineDescription`.
- **SDS-UI-172** (FDS-UI-14.6) `MachineDescriptionSection` shall treat a missing `variables` of an Interface, declared optional on `DiscoveredInterface` in `api/types.ts`, as an empty list.

### Tag tree
- **SDS-UI-166** (FDS-UI-15.1, 15.6) `TagListPage` shall offer a Fluent `TabList` with the tabs `texts.listView` "List" and `texts.treeView` "Tree", with "List" selected when the page opens.
- **SDS-UI-167** (FDS-UI-15.2, 15.4) Function `tagTreeOf` in `tags/tagTree.ts` shall build from the loaded tags a tree whose branches are the name segments before the last `.`, sorted per level by ordinal comparison.
- **SDS-UI-168** (FDS-UI-15.2) `tagTreeOf` shall key each branch by its joined name path and each tag leaf by the tag id, so a tag and a branch of one name show as siblings.
- **SDS-UI-169** (FDS-UI-15.3, 15.7) Where "Tree" is selected, `TagListPage` shall show `tagTreeOf` of every tag loaded by SDS-UI-128 in a Fluent `Tree` without paging and without `defaultOpenItems`.
- **SDS-UI-170** (FDS-UI-15.5) Each tag leaf of the tag `Tree` shall show the last segment of the tag name as a `Link` that navigates to `/tags/{tagId}`, as the list does.
- **SDS-UI-173** (FDS-UI-15.8) `tagTreeOf` shall order a branch before a tag leaf of the same name at each level, after the ordinal comparison of SDS-UI-167.

### Errors
- **SDS-UI-41** (FDS-UI-10.1) [PROPOSED] Component `ErrorSummary` shall list every message of a `configurationErrors` result above the form in a Fluent `MessageBar` of intent `error`.
- **SDS-UI-138** (FDS-UI-10.7) `ErrorSummary` shall show each error as "<field label>: <message>" with the label from `texts` for the item name, and the item name if `texts` has no label.
- **SDS-UI-42** (FDS-UI-10.2) [PROPOSED] Component `FieldError` shall show the messages of an item name as the `validationMessage` of the Fluent `Field` whose name equals that item name.
- **SDS-UI-43** (FDS-UI-10.3) [PROPOSED] `DeviceForm` and `TagForm` shall show the text that the request is invalid on an `invalid` result.
- **SDS-UI-44** (FDS-UI-10.5) [PROPOSED] `DeviceForm` and `TagForm` shall keep their input state unchanged after a `configurationErrors` or `invalid` result.
- **SDS-UI-45** (FDS-UI-10.6) [PROPOSED] `DeviceForm` and `TagForm` shall show only the messages of the result, without validation of their own.
- **SDS-UI-46** (FDS-UI-11.1) [PROPOSED] Component `UnreachableBanner`, a Fluent `MessageBar`, shall show the text that the configuration cannot be reached on any `unreachable` result of any screen.
- **SDS-UI-57** (FDS-UI-11.2, 11.3) [PROPOSED] Every screen shall show a Fluent `Toast` of intent `error` with the text that the request failed on a `serverError` result.
- **SDS-UI-58** (FDS-UI-11.2) [PROPOSED] The application root shall hold one Fluent `Toaster` that shows the toasts of SDS-UI-57.

### Build and delivery
- **SDS-UI-47** (FDS-UI-01.1) [PROPOSED] The UI source shall live in `src/Scada.ManagementService/ui`, be a workspace of the root `package.json` of SDS-PUI-12, and build to `src/Scada.ManagementService/wwwroot`.
- **SDS-UI-48** (FDS-UI-01.1) [PROPOSED] A target in `Scada.ManagementService.csproj` shall run `npm ci` at the repository root and `npm run build --workspace scada-configuration-ui` before `dotnet publish`.
- **SDS-UI-177** (FDS-UI-01.1, 01.5, 10.1, 10.2, 11.1, 11.2) [PROPOSED] The UI shall import `apiResult`, `useApiLoad`, `time`, `theme`, `PageHeader`, `ConfirmDialog`, `ErrorSummary`, `FieldError`, `UnreachableBanner`, `useResultFeedback`, and `toaster` from `@scada/ui-shared` (SDS-PUI-13) and pass its own texts.
- **SDS-UI-178** (FDS-UI-01.1) [PROPOSED] The UI shall hold no Jobs tab, no `jobs` folder, no `api/jobsApi.ts`, and no job texts, as jobs moved to the Production UI (ADR-0008).
- **SDS-UI-55** (FDS-UI-01.1) [PROPOSED] The CI workflow shall install Node 22 LTS before the .NET build.
- **SDS-UI-49** (FDS-UI-01.1) [PROPOSED] The UI shall use Vite with `@vitejs/plugin-react` and the TypeScript compiler in `strict` mode.
- **SDS-UI-50** (FDS-UI-01.1) [PROPOSED] The UI shall use React Router for the routes of the screens above.
- **SDS-UI-51** (FDS-UI-01.1) [PROPOSED] The UI shall use Fluent UI React v9 (`@fluentui/react-components`) for all components and no other component library.
- **SDS-UI-52** (FDS-UI-01.5) [PROPOSED] Module `theme.ts` of `@scada/ui-shared` shall build the single Fluent theme from theme tokens with a neutral gray brand ramp, for the industrial look.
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

Accepted risk (owner decision 2026-12-21): a settings item stored as an empty value counts as present, so the detail page shows "Not set" for it, not "Default (<value>)", as the form does.

## Open questions
- ~~**Q-01**~~ Resolved 2026-12-17 (owner): Vite.
- ~~**Q-02**~~ Resolved 2026-12-17 (owner): Fluent UI React v9 with one gray theme, not plain CSS.
- ~~**Q-03**~~ Resolved 2026-12-17 (owner): Vitest and React Testing Library.
- ~~**Q-04**~~ Resolved 2026-12-17 (owner): React Router.
- ~~**Q-05**~~ Resolved 2026-12-17 (owner): folder `ui` inside `Scada.ManagementService`, building to `wwwroot`.
- ~~**Q-06**~~ Resolved 2026-12-17 (owner): MSBuild target runs `npm ci` and `npm run build` in `dotnet publish`, CI installs Node 22 LTS.
- ~~**Q-07**~~ Resolved 2026-12-17 (owner): UI test titles start with the requirement ID, and `tools/spec-trace.py` scans them.
- ~~**Q-08**~~ Resolved 2026-12-17 (owner): yes, FDS-UI-01.5. Was: Shall the FDS state the visual style (neutral grays, color only for states)? Default: no, it stays an SDS design choice (SDS-UI-52, 53).

- ~~**Q-09**~~ Resolved 2026-12-17 (owner): FDS-UI-01.6 (tabs), 01.7 (root shows the device list), 03.5 and 06.7 (Cancel sends nothing). Was: the FDS did not state tab navigation, the root redirect, or Cancel.
- ~~**Q-10**~~ Resolved 2026-12-22 (owner): each `/` becomes a dot, SDS-UI-158.
- ~~**Q-11**~~ Resolved 2026-12-22 (owner): the data type stays unfilled, SDS-UI-159.

## Changelog
- 0.1.0 2026-12-17 @ivu — First draft: SDS-UI-01 to 51 in five groups, Q-01 to Q-07.
- 0.2.0 2026-12-17 @ivu — Owner decisions: Fluent UI React v9 with gray theme (SDS-UI-51 to 54), Q-01 to Q-07 resolved, Fluent components named in SDS-UI-14, 16, 19, 24, 26, 28, 30, 33, 41, 42, 46, Q-08 added, CI Node install split from 48 into 55.
- 0.3.0 2026-12-17 @ivu — Q-08 resolved: SDS-UI-52 to 54 implement FDS-UI-01.5. Owner kept fixed sorting by name (15, 29) and accepted own paging code beside `DataGrid` (16, 30).
- 0.4.0 2026-12-17 @ivu — Owner decisions on risks: server error and any other unmapped status as a toast (08 amended, 56 to 58, FDS-UI-11.2, 11.3), no build check of the enum copy in `api/enums.ts` (13), no paging on the server.
- 0.5.0 2026-12-17 @ivu — Owner-accepted layout guide: shell, page header, type picker, form controls, readable values (SDS-UI-59 to 90, 92), amended 14, 18, 19, 21, Q-09.
- 0.5.1 2026-12-17 @ivu — Q-09 resolved: SDS-UI-62, 65, 86 cite FDS-UI-01.6, 01.7, 03.5.
- 0.6.0 2026-12-18 @ivu — Owner decision: default settings for a new device (SDS-UI-93, 94, FDS-UI-03.6), edit shows the stored settings unchanged.
- 0.7.0 2026-12-18 @ivu — Owner decision: OPC UA settings form with InfoLabel help (SDS-UI-95 to 102), 84 amended to the types without a form.
- 0.8.0 2026-12-20 @ivu — Owner decisions for tags: SDS-UI-28 "All devices" default, 40 test-only, new 103 to 109 (headers, readable values, Cancel).
- 0.9.0 2026-12-20 @ivu — Owner decisions for TagForm: SDS-UI-33 struck, new 110 to 120 (enum names, Dropdowns, no device required, tag not found per FDS-UI-06.8, layout, null numbers). SDS-UI-09 also cites 06.8.
- 0.10.0 2026-12-20 @ivu — Owner decision: tag without device, SDS-UI-115 struck, new SDS-UI-121 to 126, SDS-UI-06 and 27 amended.
- 0.11.0 2026-12-21 @ivu — Owner decision 2026-12-21, architecture review A15: new SDS-UI-127 to 130 (`useApiLoad` hook and its use in the loads).
- 0.12.0 2026-12-21 @ivu — Implementation details from the architecture-review runs, owner decision 2026-12-21 (127).
- 0.13.0 2026-12-21 @ivu — Owner decision (UI check): FDS 05.6, 05.11, 05.12 re-pointed in 27, 107, 121, 122, 126, 28 and 113 struck (new 131 to 134), new 135 to 138, 90 and 128 reworded.
- 0.14.0 2026-12-21 @ivu — Owner decisions: SDS-UI-90 defines readable settings, SDS-UI-112 adds `UInt16`, `UInt32`, `UInt64` (9 to 11), `[PROPOSED]` dropped on 90, 131 to 138.
- 0.15.0 2026-12-21 @ivu — Owner decision (tester finding): 137 struck, new 139 shows a missing settings item as "Default (<value>)".
- 0.16.0 2026-12-22 @ivu — Owner decisions 2026-12-22: new 140 to 151 (Machine description), 152 to 154 (Automatic discovery), 155 to 160 (tags from the Machine description), Q-10, Q-11.
- 0.16.1 2026-12-22 @ivu — Owner decisions: Q-10, Q-11 resolved, new 161 (array as Json), 158 states every `/`, `[PROPOSED]` dropped on built 140 to 160.
- 0.17.0 2026-12-22 @ivu — Owner decision 2026-12-22: Machine description tree (162 to 165, replacing 146 and 155), tag tree (166 to 170).
- 0.18.0 2026-12-22 @ivu — Owner decision: discovery is always automatic, 140 replaced by 171, 149, 150, 152 to 154 struck, new 172 (no variable list), 173 (branch before tag).
- 0.19.0 2026-12-22 @ivu — Owner decision 2026-12-22: Reconnect on failed discovery switch (174 to 176).
- 0.20.0 2026-12-24 @ivu — Shared package and root workspace (SDS-UI-47, 48, 52, 66, 127 amended, new 177), Jobs tab and jobs code removed (new 178), ADR-0008.
