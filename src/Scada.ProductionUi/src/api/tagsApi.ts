import type { ApiResult } from "@scada/ui-shared";
import { tagServiceRequest } from "../config";

// SDS-TWT-21 — Configured tag as GET /api/tags returns it
export interface TagDto {
  id: string;
  name: string;
  // SDS-MLD-25 — Device and address of the tag
  deviceId: string;
  address: string;
}

// SDS-TWT-21 — Current value as GET /api/tag-values returns it
export interface TagValueDto {
  tagId: string;
  value: unknown;
  /** 0 Good, 1 Bad. */
  quality: number;
  timestamp: string;
}

// SDS-TWT-21 — GET /api/tags
export const getTags = (): Promise<ApiResult<TagDto[]>> => tagServiceRequest("GET", "/api/tags");

// SDS-TWT-21 — GET /api/tag-values with one tagId parameter per tag
export const getTagValues = (tagIds: readonly string[]): Promise<ApiResult<TagValueDto[]>> =>
  tagServiceRequest("GET", `/api/tag-values?${tagIds.map((id) => `tagId=${encodeURIComponent(id)}`).join("&")}`);
