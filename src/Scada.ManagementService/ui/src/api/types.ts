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

// SDS-UI-141 — One Interface of the discovery result of ADR-0002
export interface DiscoveredInterface {
  name: string;
  identification: Record<string, unknown>;
  placeholders: Record<string, string[]>;
  nestedPlaceholders: Record<string, string[]>;
  // SDS-UI-172 — Optional, a missing list counts as empty
  variables?: DiscoveredVariable[];
}

/** A listed variable of an Interface, as in the discovery result of ADR-0002. */
export interface DiscoveredVariable {
  component: string;
  name: string;
  address: string;
  dataType: string;
}

// SDS-UI-141 — Stored Machine description with its discovery result
export interface MachineDescriptionDto {
  reportTime: string;
  content: {
    deviceId: string;
    timestamp: string;
    profile: number;
    facets: string[];
    interfaces: DiscoveredInterface[];
  };
}
