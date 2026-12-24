import { type ApiResult, request } from "@scada/ui-shared";
import type { MachineDescriptionDto } from "./types";

const device = (deviceId: string) => `/api/devices/${encodeURIComponent(deviceId)}`;

// SDS-UI-171 — GET /api/devices/{deviceId}/machine-description
export const getMachineDescription = (deviceId: string): Promise<ApiResult<MachineDescriptionDto>> =>
  request("GET", `${device(deviceId)}/machine-description`);
