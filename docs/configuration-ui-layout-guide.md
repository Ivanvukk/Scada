# Configuration UI — layout and form guide

Accepted by the owner (@ivu) on 2026-12-17 after a review of the first device screens ("the header runs into the button, and the form asks for integers").
Applies to `src/Scada.ManagementService/ui`. The SDS lines in `configuration-ui.sds.md` are the contract; this guide gives the intent and limits behind them.
The owner wants it **minimal**: a clean, plain industrial look, not a design system.

## Rules

1. Fluent UI React v9 only. **No new packages** (no icon package, no CSS framework, no layout library).
2. Styles only with `makeStyles` and Fluent `tokens` (spacing, font, color). No `.css` files, no inline `style`, no literal colors or pixel sizes except the two max widths named below.
3. Every shown text in `texts.ts`.
4. No validation of its own in the forms (SDS-UI-45 stays). Dropdowns and tiles only choose from known enum values.
5. Behaviour of the API calls, results, errors, toasts, and banners stays as built in run 3. Existing tests keep passing; update a test only where a control changed (for example `Checkbox` → `Switch`), never weaken what it checks.

## 1. Application shell with tabs

- `AppShell` is a layout route around all screens, rendering a header bar and an `<Outlet />` below it.
- Header bar: the product name (`texts.appTitle`) on the left, and a Fluent `TabList` with the tabs **Devices** and **Tags**.
  - The selected tab follows the current path: paths under `/devices` select Devices, paths under `/tags` select Tags.
  - Selecting a tab navigates to `/devices` or `/tags`.
- The header bar uses the neutral background tokens of the gray theme, with a bottom border (`colorNeutralStroke2`).
- Content area: padding `spacingVerticalXXL` / `spacingHorizontalXXL`, max width 1200 px, left-aligned.
- `/` redirects to `/devices` (`<Navigate replace />`).

## 2. Page header and spacing

- `PageHeader({ title, actions })`: one row, the title (`Title2`, rendered as `h1`) on the left, the action buttons on the right, items centered vertically, `spacingVerticalL` below it.
- Every page stacks its parts in one column with gap `spacingVerticalL`: page header, messages (banner, message bars, error summary), content, pager.
- Pages:
  - Device list: title "Devices", action "New device" (primary).
  - Device detail: title = device name, actions "Edit" (primary) and "Back to devices".
  - Device form: title "New device" or "Edit device", no header actions (buttons are at the bottom of the form).

## 3. Device type picker (tiles)

- `DeviceTypePicker` is a Fluent `Dialog` titled "Choose a device type". Its body is a grid of Fluent `Card`s, one per entry of `deviceTypeNames`, 3 columns where the width allows (CSS grid with `repeat(auto-fill, minmax(…))` through `makeStyles`).
- Each card shows the type name (`Subtitle2`) and a one-line description from `texts.deviceTypeDescriptions` (Simulator: "Simulated values for tests and demos", OpcUa: "OPC UA server over TCP", Modbus: "Modbus TCP device").
- Selecting a card closes the dialog and returns the type number. A "Cancel" button closes it without a choice.
- Flow:
  - "New device" on the list opens the picker. A choice navigates to `/devices/new?type=<number>`. Cancel stays on the list.
  - The form shows the chosen type as text with a "Change" button that opens the picker again. On edit the type is shown the same way.
  - `/devices/new` without a valid `type` shows "No device type chosen" with a "Choose" button. The form can still be sent, and the server reports the missing type (no own validation).

## 4. Device form

- One column, max width 640 px, gap `spacingVerticalM`.
- Fields:
  - Name, Description: `Input`.
  - Device type: the picker of section 3.
  - Enabled: `Switch`.
  - Reconnect period: `Input type="number"`, label "Reconnect period (ms)".
  - Authentication: `Dropdown` with the names of a new `deviceAuthenticationNames` in `api/enums.ts` (0 None, 1 UserName, 2 Certificate), sending the number.
  - Credential ID: `Input` (there is no credentials list to choose from).
  - Settings: `Textarea`, 8 rows, vertical resize, monospace font (`fontFamilyMonospace`).
- Buttons at the bottom, left-aligned: "Save" (primary) and "Cancel". Cancel goes back to the device detail on edit and to the list on new, without sending anything.

## 5. Readable values

- List: device type name (already), Enabled as "Yes" / "No".
- Detail: a two-column grid of label and value (`makeStyles` grid, labels in `Text weight="semibold"`), with names for device type and authentication and "Yes" / "No" for Enabled. Settings in a monospace block that keeps line breaks.

## 6. OPC UA settings form with help

Owner decision 2026-12-18: OPC UA settings get real controls instead of JSON, and every settings item gets a help popup.

- `OpcUaSettingsForm` (in `devices/`) replaces the settings `Textarea` while the device type is OpcUa. Simulator and Modbus have no settings items and keep the `Textarea` (with `{}`).
- Controls, one Fluent `Field` each, in this order:
  - `endpointUrl`: `Input`.
  - `securityMode`: `Dropdown` with None, Sign, SignAndEncrypt.
  - `securityPolicy`: `Dropdown` with "Not set" and Basic256.
  - `interfaceProfile`: `Dropdown` with None and Euromap77.
  - `publishingInterval`, `sessionTimeout`, `silenceLimit`: `Input type="number"`, labels end in "(ms)".
  - `queueSize`: `Input type="number"`, empty means not set.
  - `autoAcceptUntrustedCertificates`: `Switch`.
  - `discardOldest`: `Dropdown` with "Not set", Yes, No.
- Help: each label is a Fluent `InfoLabel` (part of `@fluentui/react-components`, no new package). Its popup shows, from `texts.settingsHelp[item]`: one or two sentences of explanation, the allowed values or range, the unit, and the default. The texts mirror the rules of `OpcUaSettings.Validate()` (for example "must be more than 2 × publishing interval").
- The form keeps the settings as an object and writes it to the device `settings` string as indented JSON when saving. The UI still does no validation of its own (SDS-UI-45); the help only explains.
- New device: the controls start from `defaultSettings` (section of SDS-UI-93, 94).
- Edit, keeping the owner's "defaults only for new devices" decision:
  - An item missing from the stored JSON shows an empty control with the placeholder "Default: <value>" (dropdowns: an option "Default (<value>)"), and stays missing when saved unless the Process engineer sets it.
  - Properties in the stored JSON that the form does not know are kept unchanged when saved.
  - If the stored settings are not a JSON object, the form shows the `Textarea` with the stored text instead of the controls, so nothing is lost.
- Do not: build a generic form generator, a JSON schema, or a settings form for types without settings.

## Not in this change

- Hiding the credential field while authentication is None (not decided).
- A settings form for Simulator and Modbus (they have no settings items).
- Tag screens: they use the same shell, page header, and stack when run 4 builds them.

## Changelog
- 2026-12-17 @ivu — First version.
- 2026-12-18 @ivu — Section 6: OPC UA settings form with help popups.
