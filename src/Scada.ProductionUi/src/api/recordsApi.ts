import type { ApiResult } from "@scada/ui-shared";
import { alarmServiceRequest, eventServiceRequest } from "../config";

// SDS-MLD-79 — Event record as GET /api/events/latest returns it
export interface LatestEventDto {
  deviceId: string;
  deviceTime: string;
  severity: number;
  eventTypeName: string;
  message: string | null;
  isAlarm: boolean;
  eventId: string;
}

// SDS-MLD-79 — Alarm as GET /api/alarms/latest returns it
export interface LatestAlarmDto {
  deviceId: string;
  conditionId: string;
  active: boolean;
  severity: number;
  message: string | null;
  deviceTime: string;
}

const latest = (deviceId: string) => `latest?deviceId=${encodeURIComponent(deviceId)}&limit=10`;

// SDS-MLD-79 — GET /api/events/latest of the EventService, 10 records of one device
export const getLatestEvents = (deviceId: string): Promise<ApiResult<LatestEventDto[]>> =>
  eventServiceRequest("GET", `/api/events/${latest(deviceId)}`);

// SDS-MLD-79 — GET /api/alarms/latest of the AlarmService, 10 alarms of one device
export const getLatestAlarms = (deviceId: string): Promise<ApiResult<LatestAlarmDto[]>> =>
  alarmServiceRequest("GET", `/api/alarms/${latest(deviceId)}`);
