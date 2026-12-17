// SDS-UI-13 — DeviceType names by integer value, copied from Scada.Domain
export const deviceTypeNames: Readonly<Record<number, string>> = {
  0: "Simulator",
  1: "OpcUa",
  2: "Modbus",
};

// SDS-UI-83 — DeviceAuthentication names by integer value, copied from Scada.Domain
export const deviceAuthenticationNames: Readonly<Record<number, string>> = {
  0: "None",
  1: "UserName",
  2: "Certificate",
};
