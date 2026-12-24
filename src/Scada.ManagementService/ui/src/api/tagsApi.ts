import { type ApiResult, request } from "@scada/ui-shared";
import type { TagDto } from "./types";

/** Tag configuration without the Id, as sent to update a tag. */
export type TagInput = Omit<TagDto, "id">;

const tags = "/api/tags";
const tag = (tagId: string) => `${tags}/${encodeURIComponent(tagId)}`;
const deviceTags = (deviceId: string) => `/api/devices/${encodeURIComponent(deviceId)}/tags`;

// SDS-UI-06 — GET /api/tags
export const getTags = (): Promise<ApiResult<TagDto[]>> => request("GET", tags);

// SDS-UI-06 — GET /api/devices/{deviceId}/tags
export const getDeviceTags = (deviceId: string): Promise<ApiResult<TagDto[]>> => request("GET", deviceTags(deviceId));

// SDS-UI-06 — GET /api/tags/{tagId}
export const getTag = (tagId: string): Promise<ApiResult<TagDto>> => request("GET", tag(tagId));

// SDS-UI-06 — POST /api/devices/{deviceId}/tags
export const createTag = (deviceId: string, input: Omit<TagInput, "deviceId">): Promise<ApiResult<TagDto>> =>
  request("POST", deviceTags(deviceId), input);

// SDS-UI-06, SDS-UI-123 — POST /api/tags for a tag without device
export const createTagWithoutDevice = (input: Omit<TagInput, "deviceId">): Promise<ApiResult<TagDto>> =>
  request("POST", tags, input);

// SDS-UI-06 — PUT /api/tags/{tagId}
export const updateTag = (tagId: string, input: TagInput): Promise<ApiResult<TagDto>> =>
  request("PUT", tag(tagId), input);

// SDS-UI-06 — DELETE /api/tags/{tagId}
export const deleteTag = (tagId: string): Promise<ApiResult<void>> => request("DELETE", tag(tagId));
