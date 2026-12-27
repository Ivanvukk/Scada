// SDS-JOB-121 — Device as the JobService device list returns it
export interface DeviceDto {
  id: string;
  name: string;
}

// SDS-JOB-153 — Recipe of a device as the JobService returns it
export interface RecipeDto {
  name: string;
  description: string;
}

// SDS-JOB-67 — Production job as returned by the JobService
export interface JobDto {
  id: string;
  deviceId: string;
  /** Planned day as yyyy-MM-dd. */
  plannedDay: string;
  // SDS-JOB-165 — Planned start time as HH:mm
  plannedStart: string;
  jobName: string;
  jobDescription: string;
  customerName: string;
  productionDatasetName: string;
  productionDatasetDescription: string;
  material: string;
  productName: string;
  productDescription: string;
  continueAtJobEnd: boolean;
  nominalParts: number;
  nominalBoxParts: number;
  expectedCycleTime: number;
  mouldId: string;
  numCavities: number;
  /** 0 Not sent, 1 Sent, 2 Send failed. */
  sendState: number;
  sentAt: string | null;
  sendFailureReason: string | null;
  // SDS-JOB-183 — Run state as last member
  /** 0 Not run, 1 Starting, 2 Running, 3 Finished, 4 Stopped. */
  runState: number;
}

// SDS-JOB-67 — Job data as sent to create or change a job
export type JobInput = Omit<JobDto, "id" | "sendState" | "sentAt" | "sendFailureReason" | "runState">;
