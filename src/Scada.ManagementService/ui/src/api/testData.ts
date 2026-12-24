import type { DeviceDto, JobDto, TagDto } from "./types";

export const deviceId = "0193a2b4-0000-7000-8000-000000000001";
export const tagId = "0193a2b4-0000-7000-8000-000000000002";

/** A device as the interface returns it: enums as numbers, settings as a JSON string. */
export const device: DeviceDto = {
  id: deviceId,
  name: "Press 1",
  description: "Injection press",
  deviceType: 1,
  isEnabled: true,
  reconnectPeriod: 5000,
  authentication: 0,
  credentialId: null,
  settings: '{"endpointUrl":"opc.tcp://press-1:4840"}',
};

/** A tag as the interface returns it. */
export const tag: TagDto = {
  id: tagId,
  deviceId,
  name: "PRESS_1_TEMP",
  description: "Barrel temperature",
  tagType: 0,
  dataAccess: 0,
  dataType: 6,
  isEnabled: true,
  address: "ns=2;s=Temp",
  engineeringUnit: "C",
  rawMin: null,
  rawMax: null,
  scaledMin: 0,
  scaledMax: 400,
  decimalPlaces: 1,
  scanRate: 1000,
  deadband: 0.5,
};

export const jobId = "0193a2b4-0000-7000-8000-000000000003";

/** A job as the interface returns it, not sent yet, planned for 2026-12-24. */
export const job: JobDto = {
  id: jobId,
  deviceId,
  plannedDay: "2026-12-24",
  jobName: "JOB-1",
  jobDescription: "Housing run",
  customerName: "Customer A",
  productionDatasetName: "DS-1",
  productionDatasetDescription: "Dataset 1",
  material: "PP",
  productName: "Housing",
  productDescription: "Front housing",
  continueAtJobEnd: false,
  nominalParts: 1000,
  nominalBoxParts: 50,
  expectedCycleTime: 12.5,
  mouldId: "M-7",
  numCavities: 4,
  sendState: 0,
  sentAt: null,
  sendFailureReason: null,
};
