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

// SDS-UI-110 — TagType names by integer value, copied from Scada.Domain
export const tagTypeNames: Readonly<Record<number, string>> = {
  0: "Input",
  1: "Output",
  2: "Calculated",
  3: "Virtual",
};

// SDS-UI-111 — DataAccess names by integer value, copied from Scada.Domain
export const dataAccessNames: Readonly<Record<number, string>> = {
  0: "ReadOnly",
  1: "WriteOnly",
  2: "ReadWrite",
};

// SDS-UI-112 — DataType names by integer value, copied from Scada.Domain
export const dataTypeNames: Readonly<Record<number, string>> = {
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
};

// SDS-JOB-68 — Job send state names by integer value
export const jobSendStateNames: Readonly<Record<number, string>> = {
  0: "Not sent",
  1: "Sent",
  2: "Send failed",
};
