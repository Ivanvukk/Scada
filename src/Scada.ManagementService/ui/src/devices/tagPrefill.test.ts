import { describe, expect, it } from "vitest";
import { dataTypeNames } from "../api/enums";
import { tagPrefillOf } from "./tagPrefill";

const variable = { component: "IMM_Acme_12345", name: "ActualCycleTime", address: "imm=IMM_Acme_12345/x#Y", dataType: "Double" };
const dataTypeOf = (dataType: string) => tagPrefillOf("d-1", "Press 1", { ...variable, dataType }).dataType;
const nameOf = (value: number | undefined) => (value === undefined ? undefined : dataTypeNames[value]);

describe("tagPrefillOf", () => {
  it("FDS-UI-14.2, SDS-UI-156 carries the device id and the reported address", () => {
    const prefill = tagPrefillOf("d-1", "Press 1", variable);

    expect(prefill.deviceId).toBe("d-1");
    expect(prefill.address).toBe("imm=IMM_Acme_12345/x#Y");
  });

  it("FDS-UI-14.3, SDS-UI-158 names the tag device.component.variable", () => {
    expect(tagPrefillOf("d-1", "Press 1", variable).name).toBe("Press 1.IMM_Acme_12345.ActualCycleTime");
  });

  it("FDS-UI-14.3, SDS-UI-158 replaces each / of the component and of the variable path by a dot", () => {
    const nested = { ...variable, component: "InjectionUnit_1/TemperatureZone_1", name: "Temperature/Actual" };

    expect(tagPrefillOf("d-1", "Press 1", nested).name).toBe("Press 1.InjectionUnit_1.TemperatureZone_1.Temperature.Actual");
  });

  it("FDS-UI-14.4, SDS-UI-159 takes the DataType of the same name for every built-in type name it knows", () => {
    for (const [value, name] of Object.entries(dataTypeNames)) {
      expect(dataTypeOf(name)).toBe(Number(value));
    }
  });

  it("FDS-UI-14.4, SDS-UI-159 takes Int32 for Enumeration and Json for Structure", () => {
    expect(nameOf(dataTypeOf("Enumeration"))).toBe("Int32");
    expect(nameOf(dataTypeOf("Structure"))).toBe("Json");
  });

  it("FDS-UI-14.4, SDS-UI-161 takes Json for Array", () => {
    expect(nameOf(dataTypeOf("Array"))).toBe("Json");
  });

  it("FDS-UI-14.4, SDS-UI-159 leaves the data type unfilled for a type without a match", () => {
    expect(dataTypeOf("DateTime")).toBeUndefined();
    expect(dataTypeOf("LocalizedText")).toBeUndefined();
  });
});
