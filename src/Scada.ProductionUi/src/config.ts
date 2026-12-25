import { request, type ApiResult } from "@scada/ui-shared";

/** JobService base address from /config.json, empty until {@link loadConfig} has read it. */
let jobServiceUrl = "";

/** TagService base address from /config.json, empty until {@link loadConfig} has read it. */
let tagServiceUrl = "";

/** Reads the runtime configuration of the static host. */
// SDS-PUI-04, SDS-TWT-20 — Read jobServiceUrl and tagServiceUrl from /config.json
export async function loadConfig(): Promise<void> {
  const response = await fetch("/config.json");
  const config = (await response.json()) as { jobServiceUrl: string; tagServiceUrl: string };
  jobServiceUrl = config.jobServiceUrl;
  tagServiceUrl = config.tagServiceUrl;
}

/** Sends one request to the JobService. */
// SDS-PUI-11 — Every JobService request through the shared request, JobService prefix
export const jobServiceRequest = <T>(method: string, path: string, body?: unknown): Promise<ApiResult<T>> =>
  request<T>(method, `${jobServiceUrl}${path}`, body);

/** Sends one request to the TagService. */
// SDS-TWT-20 — Shared request with the TagService prefix
export const tagServiceRequest = <T>(method: string, path: string, body?: unknown): Promise<ApiResult<T>> =>
  request<T>(method, `${tagServiceUrl}${path}`, body);
