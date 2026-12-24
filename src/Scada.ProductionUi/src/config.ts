import { request, type ApiResult } from "@scada/ui-shared";

/** JobService base address from /config.json, empty until {@link loadConfig} has read it. */
let jobServiceUrl = "";

/** Reads the runtime configuration of the static host. */
// SDS-PUI-04 — Read jobServiceUrl from /config.json
export async function loadConfig(): Promise<void> {
  const response = await fetch("/config.json");
  const config = (await response.json()) as { jobServiceUrl: string };
  jobServiceUrl = config.jobServiceUrl;
}

/** Sends one request to the JobService. */
// SDS-PUI-11 — Every request through the shared request, JobService prefix
export const jobServiceRequest = <T>(method: string, path: string, body?: unknown): Promise<ApiResult<T>> =>
  request<T>(method, `${jobServiceUrl}${path}`, body);
