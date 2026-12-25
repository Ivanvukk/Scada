import { type ApiResult, request } from "@scada/ui-shared";
import type { DeviceDto } from "./types";

/** Device configuration without the Id, as sent to create or update a device. */
export type DeviceInput = Omit<DeviceDto, "id">;

const devices = "/api/devices";
const device = (deviceId: string) => `${devices}/${encodeURIComponent(deviceId)}`;

// SDS-UI-05 — GET /api/devices
export const getDevices = (): Promise<ApiResult<DeviceDto[]>> => request("GET", devices);

// SDS-UI-05 — GET /api/devices/{deviceId}
export const getDevice = (deviceId: string): Promise<ApiResult<DeviceDto>> => request("GET", device(deviceId));

// SDS-UI-05 — POST /api/devices
export const createDevice = (input: DeviceInput): Promise<ApiResult<DeviceDto>> => request("POST", devices, input);

// SDS-UI-05 — PUT /api/devices/{deviceId}
export const updateDevice = (deviceId: string, input: DeviceInput): Promise<ApiResult<DeviceDto>> =>
  request("PUT", device(deviceId), input);

// SDS-UI-05 — DELETE /api/devices/{deviceId}
export const deleteDevice = (deviceId: string): Promise<ApiResult<void>> => request("DELETE", device(deviceId));
