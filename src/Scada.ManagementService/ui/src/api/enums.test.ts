import { describe, expect, it } from "vitest";
import { deviceAuthenticationNames, deviceTypeNames } from "./enums";

describe("deviceTypeNames", () => {
  it("FDS-UI-02.4, FDS-UI-05.5, SDS-UI-13 names every DeviceType value of Scada.Domain", () => {
    expect(deviceTypeNames).toEqual({ 0: "Simulator", 1: "OpcUa", 2: "Modbus" });
  });
});

describe("deviceAuthenticationNames", () => {
  it("FDS-UI-02.4, FDS-UI-03.1, SDS-UI-83 names every DeviceAuthentication value of Scada.Domain", () => {
    expect(deviceAuthenticationNames).toEqual({ 0: "None", 1: "UserName", 2: "Certificate" });
  });
});
