// SDS-UI-93 — OpcUaSettings defaults, camelCase names, enums by name
const opcUaDefaults = {
  endpointUrl: "",
  securityMode: "SignAndEncrypt",
  publishingInterval: 500,
  sessionTimeout: 60000,
  autoAcceptUntrustedCertificates: false,
  silenceLimit: 2000,
  queueSize: null,
  discardOldest: null,
  interfaceProfile: "None",
  // SDS-UI-174 — Reconnect on failed discovery, on by default
  reconnectOnFailedDiscovery: true,
  securityPolicy: null,
};

// SDS-UI-93 — Default settings by DeviceType number
export const defaultSettings: Readonly<Record<number, object>> = {
  0: {},
  1: opcUaDefaults,
  2: {},
};

// SDS-UI-94 — Indented default settings JSON of a device type
export function defaultSettingsText(deviceType: number): string {
  return JSON.stringify(defaultSettings[deviceType] ?? {}, null, 2);
}
