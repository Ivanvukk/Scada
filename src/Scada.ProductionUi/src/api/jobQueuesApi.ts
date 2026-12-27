import type { ApiResult } from "@scada/ui-shared";
import { jobServiceRequest } from "../config";

// SDS-JOB-188, SDS-JOB-203 — Job queue as the JobService returns it
export interface JobQueueDto {
  deviceId: string;
  day: string;
  /** 0 Off, 1 On, 2 Waiting. */
  state: number;
  reason: string | null;
  currentJobId: string | null;
  changedAt: string;
}

const queues = "/api/job-queues";
const queue = (deviceId: string) => `${queues}/${encodeURIComponent(deviceId)}`;

// SDS-JOB-203 — GET /api/job-queues
export const getJobQueues = (): Promise<ApiResult<JobQueueDto[]>> => jobServiceRequest("GET", queues);

// SDS-JOB-202 — PUT /api/job-queues/{deviceId}
export const switchJobQueue = (deviceId: string, enabled: boolean): Promise<ApiResult<JobQueueDto>> =>
  jobServiceRequest("PUT", queue(deviceId), { enabled });

// SDS-JOB-202 — POST /api/job-queues/{deviceId}/confirm
export const confirmNextJob = (deviceId: string): Promise<ApiResult<JobQueueDto>> =>
  jobServiceRequest("POST", `${queue(deviceId)}/confirm`);
