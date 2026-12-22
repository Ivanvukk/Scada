import { describe, expect, it } from "vitest";
import { defaultSettings, defaultSettingsText } from "./defaultSettings";
import { deviceTypeNames } from "./enums";

// Properties of OpcUaSettings in Scada.OpcUaDeviceService/OpcUa/OpcUaSettings.cs, as camelCase JSON names.
const opcUaSettingsProperties = [
  "endpointUrl",
  "securityMode",
  "publishingInterval",
  "sessionTimeout",
  "autoAcceptUntrustedCertificates",
  "silenceLimit",
  "queueSize",
  "discardOldest",
  "interfaceProfile",
  "reconnectOnFailedDiscovery",
  "securityPolicy",
];

describe("defaultSettings", () => {
  it("FDS-UI-03.6, SDS-UI-93 has default settings for every device type", () => {
    expect(Object.keys(defaultSettings).sort()).toEqual(Object.keys(deviceTypeNames).sort());
  });

  it("FDS-UI-03.6, SDS-UI-93 uses an empty object for Simulator and Modbus", () => {
    expect(defaultSettings[0]).toEqual({});
    expect(defaultSettings[2]).toEqual({});
  });

  it("FDS-UI-03.6, SDS-UI-93 lists the same properties as OpcUaSettings", () => {
    expect(Object.keys(defaultSettings[1]).sort()).toEqual([...opcUaSettingsProperties].sort());
  });

  it("FDS-UI-03.6, SDS-UI-93 mirrors the OpcUaSettings defaults with enums by name", () => {
    expect(defaultSettings[1]).toEqual({
      endpointUrl: "",
      securityMode: "SignAndEncrypt",
      publishingInterval: 500,
      sessionTimeout: 60000,
      autoAcceptUntrustedCertificates: false,
      silenceLimit: 2000,
      queueSize: null,
      discardOldest: null,
      interfaceProfile: "None",
      reconnectOnFailedDiscovery: true,
      securityPolicy: null,
    });
  });

  it("FDS-UI-16.1, SDS-UI-174 turns Reconnect on failed discovery on by default", () => {
    expect(defaultSettings[1]).toHaveProperty("reconnectOnFailedDiscovery", true);
  });

  it("FDS-UI-03.6, SDS-UI-94 gives the defaults as JSON indented by 2 spaces", () => {
    expect(defaultSettingsText(1)).toBe(JSON.stringify(defaultSettings[1], null, 2));
    expect(defaultSettingsText(1)).toContain('\n  "endpointUrl": ""');
    expect(defaultSettingsText(0)).toBe("{}");
  });
});
