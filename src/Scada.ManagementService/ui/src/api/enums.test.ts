import { describe, expect, it } from "vitest";
import { dataAccessNames, dataTypeNames, deviceAuthenticationNames, deviceTypeNames, tagTypeNames } from "./enums";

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

describe("tag enum names", () => {
  it("FDS-UI-05.3, FDS-UI-06.1, SDS-UI-110, SDS-UI-111, SDS-UI-112 names every TagType, DataAccess, and DataType value of Scada.Domain", () => {
    expect(tagTypeNames).toEqual({ 0: "Input", 1: "Output", 2: "Calculated", 3: "Virtual" });
    expect(dataAccessNames).toEqual({ 0: "ReadOnly", 1: "WriteOnly", 2: "ReadWrite" });
    expect(dataTypeNames).toEqual({
      0: "Boolean",
      1: "Byte",
      2: "Int16",
      3: "Int32",
      4: "Int64",
      5: "Float",
      6: "Double",
      7: "String",
      8: "Json",
      9: "UInt16",
      10: "UInt32",
      11: "UInt64",
    });
  });
});

describe("dataTypeNames", () => {
  it("FDS-UI-06.1, SDS-UI-112 offers the unsigned data types UInt16, UInt32, and UInt64", () => {
    expect(Object.values(dataTypeNames)).toEqual(expect.arrayContaining(["UInt16", "UInt32", "UInt64"]));
  });
});
