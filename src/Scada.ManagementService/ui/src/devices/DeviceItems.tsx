import { Label, Text } from "@fluentui/react-components";
import { deviceTypeNames } from "../api/enums";
import type { DeviceDto } from "../api/types";
import { texts } from "../texts";

/** Shown text of each device item. */
function shownValue(device: DeviceDto, item: keyof typeof texts.deviceItems): string {
  switch (item) {
    case "deviceType":
      return deviceTypeNames[device.deviceType] ?? String(device.deviceType);
    case "isEnabled":
      return device.isEnabled ? texts.yes : texts.no;
    case "credentialId":
      return device.credentialId ?? "";
    default:
      return String(device[item]);
  }
}

/** Every item of one device configuration. */
// SDS-UI-18 — Show every item of the device
export function DeviceItems({ device }: { device: DeviceDto }) {
  const items = Object.keys(texts.deviceItems) as (keyof typeof texts.deviceItems)[];
  return (
    <dl>
      {items.map((item) => (
        <div key={item}>
          <dt>
            <Label>{texts.deviceItems[item]}</Label>
          </dt>
          <dd>
            <Text>{shownValue(device, item)}</Text>
          </dd>
        </div>
      ))}
    </dl>
  );
}
