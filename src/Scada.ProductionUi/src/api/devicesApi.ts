import type { ApiResult } from "@scada/ui-shared";
import { jobServiceRequest } from "../config";
import type { DeviceDto } from "./types";

// SDS-JOB-121 — GET /api/devices of the JobService
export const getDevices = (): Promise<ApiResult<DeviceDto[]>> => jobServiceRequest("GET", "/api/devices");
