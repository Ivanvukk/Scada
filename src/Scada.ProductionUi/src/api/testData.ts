import type { DeviceDto, JobDto } from "./types";

/** JobService address that the test setup reads from /config.json. */
export const jobServiceUrl = "https://jobs.test";

/** TagService address that the test setup reads from /config.json. */
export const tagServiceUrl = "https://tags.test";

/** EventService address that the test setup reads from /config.json. */
export const eventServiceUrl = "https://events.test";

/** AlarmService address that the test setup reads from /config.json. */
export const alarmServiceUrl = "https://alarms.test";

export const deviceId = "0193a2b4-0000-7000-8000-000000000001";

/** A device as the JobService device list returns it. */
export const device: DeviceDto = { id: deviceId, name: "Press 1" };

export const jobId = "0193a2b4-0000-7000-8000-000000000003";

/** A job as the JobService returns it, not sent yet, planned for 2026-12-24. */
export const job: JobDto = {
  id: jobId,
  deviceId,
  plannedDay: "2026-12-24",
  plannedStart: "06:30",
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
  runState: 0,
};
