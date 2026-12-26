import type { ApiResult } from "@scada/ui-shared";
import { tagServiceRequest } from "../config";

// SDS-MLD-24 — E77 device as GET /api/devices returns it
export interface E77DeviceDto {
  id: string;
  name: string;
}

// SDS-MLD-24 — Listed variable of an Interface
export interface MachineVariable {
  component: string;
  name: string;
  address: string;
  dataType: string;
}

// SDS-MLD-24 — Interface of the Machine description content
export interface MachineInterface {
  name: string;
  identification: Record<string, unknown>;
  /** A missing list counts as empty. */
  variables?: MachineVariable[];
}

// SDS-MLD-24 — Machine description content as the TagService returns it
export interface MachineDescriptionContent {
  interfaces?: MachineInterface[];
}

// SDS-MLD-24, SDS-MLD-85 — The actions of the action endpoint
export type MouldingAction =
  | "StartJob"
  | "InterruptJob"
  | "FinishJob"
  | "StopAtCycleEnd"
  | "ResetJobCounters"
  | "EnableAutomaticRun"
  | "DisableAutomaticRun"
  | "ReleaseProduction"
  | "WithdrawProductionRelease"
  | "SetMESMessage"
  | "ClearMESMessage"
  | "SetMachineTime";

// SDS-MLD-85 — Body of the action SetMESMessage
export interface MesMessage {
  id: string;
  message: string;
  severity: number;
}

// SDS-MLD-24 — Answer of the action endpoint
export interface ActionResultDto {
  accepted: boolean;
  reason: string | null;
}

const device = (deviceId: string) => `/api/devices/${encodeURIComponent(deviceId)}`;

// SDS-MLD-24 — GET /api/devices
export const getE77Devices = (): Promise<ApiResult<E77DeviceDto[]>> => tagServiceRequest("GET", "/api/devices");

// SDS-MLD-24 — GET /api/devices/{id}/machine-description
export const getMachineDescription = (deviceId: string): Promise<ApiResult<MachineDescriptionContent>> =>
  tagServiceRequest("GET", `${device(deviceId)}/machine-description`);

// SDS-MLD-24 — POST /api/devices/{id}/actions/{action}
export const callAction = (
  deviceId: string,
  action: MouldingAction,
  message?: MesMessage,
): Promise<ApiResult<ActionResultDto>> =>
  tagServiceRequest("POST", `${device(deviceId)}/actions/${action}`, message);
