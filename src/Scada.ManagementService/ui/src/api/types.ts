// SDS-UI-07 — Device configuration as sent and returned by the interface
export interface DeviceDto {
  id: string;
  name: string;
  description: string;
  deviceType: number;
  isEnabled: boolean;
  reconnectPeriod: number;
  authentication: number;
  credentialId: string | null;
  settings: string;
}

// SDS-UI-07 — Tag configuration as sent and returned by the interface
export interface TagDto {
  id: string;
  // SDS-UI-126 — Null for a tag without device
  deviceId: string | null;
  name: string;
  description: string;
  tagType: number;
  dataAccess: number;
  dataType: number;
  isEnabled: boolean;
  address: string;
  engineeringUnit: string;
  rawMin: number | null;
  rawMax: number | null;
  scaledMin: number | null;
  scaledMax: number | null;
  decimalPlaces: number;
  scanRate: number;
  deadband: number;
}
