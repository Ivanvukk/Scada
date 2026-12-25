import { jobSendStateNames } from "../api/enums";
import type { DeviceDto, JobDto } from "../api/types";
import { formatLocalTime } from "@scada/ui-shared";
import { texts } from "../texts";

// SDS-JOB-75 — Device name, or the deviceId without such device
export function deviceText(deviceId: string, devices: DeviceDto[] | undefined): string {
  return devices?.find((device) => device.id === deviceId)?.name ?? deviceId;
}

/** Shown send state of a job. */
export function sendStateText(job: JobDto): string {
  const state = jobSendStateNames[job.sendState] ?? String(job.sendState);
  // SDS-JOB-78 — Sent with the local send time
  if (job.sendState === 1 && job.sentAt !== null) {
    return texts.jobStateDetail(state, formatLocalTime(job.sentAt));
  }
  // SDS-JOB-80 — Send failed with its reason
  if (job.sendState === 2 && job.sendFailureReason !== null) {
    return texts.jobStateDetail(state, job.sendFailureReason);
  }
  return state;
}
