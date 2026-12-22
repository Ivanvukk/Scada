import { dataTypeNames } from "../api/enums";
import type { DiscoveredVariable } from "../api/types";

/** Router state of `/tags/new` that fills the tag form from a listed variable. */
// SDS-UI-156 — Router state TagPrefill of the tag form
export interface TagPrefill {
  deviceId: string;
  name: string;
  address: string;
  /** DataType value, undefined when the reported data type has no match. */
  dataType: number | undefined;
}

// SDS-UI-159, SDS-UI-161 — Enumeration as Int32, Structure and Array as Json
const reportedTypes: Readonly<Record<string, string>> = {
  Enumeration: "Int32",
  Structure: "Json",
  Array: "Json",
};

// SDS-UI-159 — DataType value of the reported data type name
function dataTypeOf(reported: string): number | undefined {
  const name = reportedTypes[reported] ?? reported;
  const entry = Object.entries(dataTypeNames).find(([, typeName]) => typeName === name);
  return entry === undefined ? undefined : Number(entry[0]);
}

// SDS-UI-158 — Name as device.component.variable, each "/" as "."
export function tagPrefillOf(deviceId: string, deviceName: string, variable: DiscoveredVariable): TagPrefill {
  const name = [deviceName, variable.component.replaceAll("/", "."), variable.name.replaceAll("/", ".")].join(".");
  return { deviceId, name, address: variable.address, dataType: dataTypeOf(variable.dataType) };
}
