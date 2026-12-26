import { request, type ApiResult } from "@scada/ui-shared";

/** JobService base address from /config.json, empty until {@link loadConfig} has read it. */
let jobServiceUrl = "";

/** TagService base address from /config.json, empty until {@link loadConfig} has read it. */
let tagServiceUrl = "";

/** EventService base address from /config.json, empty until {@link loadConfig} has read it. */
let eventServiceUrl = "";

/** AlarmService base address from /config.json, empty until {@link loadConfig} has read it. */
let alarmServiceUrl = "";

/** Reads the runtime configuration of the static host. */
// SDS-PUI-04, SDS-TWT-20, SDS-MLD-78 — Read the service addresses from /config.json
export async function loadConfig(): Promise<void> {
  const response = await fetch("/config.json");
  const config = (await response.json()) as {
    jobServiceUrl: string;
    tagServiceUrl: string;
    eventServiceUrl: string;
    alarmServiceUrl: string;
  };
  jobServiceUrl = config.jobServiceUrl;
  tagServiceUrl = config.tagServiceUrl;
  eventServiceUrl = config.eventServiceUrl;
  alarmServiceUrl = config.alarmServiceUrl;
}

/** Sends one request to the JobService. */
// SDS-PUI-11 — Every JobService request through the shared request, JobService prefix
export const jobServiceRequest = <T>(method: string, path: string, body?: unknown): Promise<ApiResult<T>> =>
  request<T>(method, `${jobServiceUrl}${path}`, body);

/** Sends one request to the TagService. */
// SDS-TWT-20 — Shared request with the TagService prefix
export const tagServiceRequest = <T>(method: string, path: string, body?: unknown): Promise<ApiResult<T>> =>
  request<T>(method, `${tagServiceUrl}${path}`, body);

/** Sends one request to the EventService. */
// SDS-MLD-78 — Shared request with the EventService prefix
export const eventServiceRequest = <T>(method: string, path: string, body?: unknown): Promise<ApiResult<T>> =>
  request<T>(method, `${eventServiceUrl}${path}`, body);

/** Sends one request to the AlarmService. */
// SDS-MLD-78 — Shared request with the AlarmService prefix
export const alarmServiceRequest = <T>(method: string, path: string, body?: unknown): Promise<ApiResult<T>> =>
  request<T>(method, `${alarmServiceUrl}${path}`, body);
