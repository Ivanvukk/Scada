import { describe, expect, it } from "vitest";
import { deviceTypeNames } from "./enums";

describe("deviceTypeNames", () => {
  it("FDS-UI-02.4, FDS-UI-05.5, SDS-UI-13 names every DeviceType value of Scada.Domain", () => {
    expect(deviceTypeNames).toEqual({ 0: "Simulator", 1: "OpcUa", 2: "Modbus" });
  });
});
