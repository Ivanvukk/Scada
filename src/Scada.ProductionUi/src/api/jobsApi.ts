import type { ApiResult } from "@scada/ui-shared";
import { jobServiceRequest } from "../config";
import type { JobDto, JobInput, RecipeDto } from "./types";

const jobs = "/api/jobs";
const job = (jobId: string) => `${jobs}/${encodeURIComponent(jobId)}`;

// SDS-JOB-66 — GET /api/jobs?day=yyyy-MM-dd
export const getJobs = (day: string): Promise<ApiResult<JobDto[]>> =>
  jobServiceRequest("GET", `${jobs}?day=${encodeURIComponent(day)}`);

// SDS-JOB-66 — POST /api/jobs
export const createJob = (input: JobInput): Promise<ApiResult<JobDto>> => jobServiceRequest("POST", jobs, input);

// SDS-JOB-66 — PUT /api/jobs/{jobId}
export const updateJob = (jobId: string, input: JobInput): Promise<ApiResult<JobDto>> =>
  jobServiceRequest("PUT", job(jobId), input);

// SDS-JOB-66 — DELETE /api/jobs/{jobId}
export const deleteJob = (jobId: string): Promise<ApiResult<void>> => jobServiceRequest("DELETE", job(jobId));

// SDS-JOB-66 — POST /api/jobs/{jobId}/send
export const sendJob = (jobId: string): Promise<ApiResult<JobDto>> => jobServiceRequest("POST", `${job(jobId)}/send`);

// SDS-JOB-150 — POST /api/jobs/send-day?day=yyyy-MM-dd
export const sendDay = (day: string): Promise<ApiResult<void>> =>
  jobServiceRequest("POST", `${jobs}/send-day?day=${encodeURIComponent(day)}`);

// SDS-JOB-153 — GET /api/devices/{deviceId}/recipes
export const getRecipes = (deviceId: string): Promise<ApiResult<RecipeDto[]>> =>
  jobServiceRequest("GET", `/api/devices/${encodeURIComponent(deviceId)}/recipes`);
