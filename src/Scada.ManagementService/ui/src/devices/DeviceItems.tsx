import { makeStyles, Text, tokens } from "@fluentui/react-components";
import type { ReactNode } from "react";
import { defaultSettings } from "../api/defaultSettings";
import { deviceAuthenticationNames, deviceTypeNames } from "../api/enums";
import type { DeviceDto } from "../api/types";
import { texts } from "../texts";
import { opcUa, parseObject } from "./DeviceForm";
import { defaultTextOf, nameOf, type OpcUaSettingsItem, type SettingsObject } from "./OpcUaSettingsForm";

/** Styles of the item grid, shared with the Machine description section. */
export const useItemStyles = makeStyles({
  // SDS-UI-89 — Two-column grid of label and value
  grid: {
    display: "grid",
    gridTemplateColumns: "max-content 1fr",
    columnGap: tokens.spacingHorizontalXXL,
    rowGap: tokens.spacingVerticalS,
    margin: 0,
  },
  value: {
    margin: 0,
  },
  // SDS-UI-90 — Monospace settings block that keeps line breaks
  settings: {
    fontFamily: tokens.fontFamilyMonospace,
    whiteSpace: "pre-wrap",
    wordBreak: "break-word",
    margin: 0,
  },
});

// SDS-UI-88 — Names for device type and authentication, Yes or No
function shownValue(device: DeviceDto, item: keyof typeof texts.deviceItems): string {
  switch (item) {
    case "deviceType":
      return deviceTypeNames[device.deviceType] ?? String(device.deviceType);
    case "authentication":
      return deviceAuthenticationNames[device.authentication] ?? String(device.authentication);
    case "isEnabled":
      return device.isEnabled ? texts.yes : texts.no;
    case "credentialId":
      return device.credentialId ?? "";
    default:
      return String(device[item]);
  }
}

/** Every item of one device configuration. */
// SDS-UI-18, SDS-UI-89 — Every device item as label and value
export function DeviceItems({ device }: { device: DeviceDto }) {
  const styles = useItemStyles();
  const items = Object.keys(texts.deviceItems) as (keyof typeof texts.deviceItems)[];
  // SDS-UI-136, SDS-UI-90 — Settings read as items only for OpcUa JSON objects
  const settings = device.deviceType === opcUa ? parseObject(device.settings) : null;
  const settingsItems = Object.keys(texts.settingsItems) as OpcUaSettingsItem[];
  const row = (key: string, label: string, value: ReactNode) => [
    <dt key={`${key}-label`}>
      <Text weight="semibold">{label}</Text>
    </dt>,
    <dd key={`${key}-value`} className={styles.value}>
      {value}
    </dd>,
  ];
  return (
    <dl className={styles.grid}>
      {items.map((item) =>
        item !== "settings"
          ? row(item, texts.deviceItems[item], <Text>{shownValue(device, item)}</Text>)
          : settings === null
            ? // SDS-UI-90 — Raw settings text when not readable as items
              row(item, texts.deviceItems[item], <pre className={styles.settings}>{device.settings}</pre>)
            : // SDS-UI-136 — Each settings item with its label and value text
              settingsItems.map((settingsItem) =>
                row(
                  settingsItem,
                  texts.settingsItems[settingsItem],
                  <Text>
                    {settingsItem in settings
                      ? nameOf(settingsItem, settings[settingsItem])
                      : // SDS-UI-139 — Missing item shows the form's Default text
                        defaultTextOf(settingsItem, defaultSettings[opcUa] as SettingsObject)}
                  </Text>,
                ),
              ),
      )}
    </dl>
  );
}
