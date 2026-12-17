import { makeStyles, Text, tokens } from "@fluentui/react-components";
import { deviceAuthenticationNames, deviceTypeNames } from "../api/enums";
import type { DeviceDto } from "../api/types";
import { texts } from "../texts";

const useStyles = makeStyles({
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
  const styles = useStyles();
  const items = Object.keys(texts.deviceItems) as (keyof typeof texts.deviceItems)[];
  return (
    <dl className={styles.grid}>
      {items.map((item) => [
        <dt key={`${item}-label`}>
          <Text weight="semibold">{texts.deviceItems[item]}</Text>
        </dt>,
        <dd key={`${item}-value`} className={styles.value}>
          {item === "settings" ? (
            <pre className={styles.settings}>{device.settings}</pre>
          ) : (
            <Text>{shownValue(device, item)}</Text>
          )}
        </dd>,
      ])}
    </dl>
  );
}
