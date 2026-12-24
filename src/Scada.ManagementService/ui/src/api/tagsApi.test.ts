import { afterEach, describe, expect, it, vi } from "vitest";
import { json, stubFetch } from "@scada/ui-shared/fetchDouble";
import { createTag, createTagWithoutDevice, deleteTag, getDeviceTags, getTag, getTags, updateTag } from "./tagsApi";
import { deviceId, tag, tagId } from "./testData";

afterEach(() => {
  vi.unstubAllGlobals();
});

const { id: _id, ...input } = tag;
const { deviceId: _deviceId, ...newTag } = input;

describe("tagsApi", () => {
  it("FDS-UI-05.1, SDS-UI-06 lists all tags with GET /api/tags", async () => {
    const calls = stubFetch(() => json(200, [tag]));

    expect(await getTags()).toEqual({ kind: "ok", value: [tag] });
    expect(calls).toMatchObject([{ method: "GET", url: "/api/tags" }]);
  });

  it("FDS-UI-05.7, SDS-UI-06 lists the tags of one device with GET /api/devices/{deviceId}/tags", async () => {
    const calls = stubFetch(() => json(200, [tag]));

    expect(await getDeviceTags(deviceId)).toEqual({ kind: "ok", value: [tag] });
    expect(calls).toMatchObject([{ method: "GET", url: `/api/devices/${deviceId}/tags` }]);
  });

  it("FDS-UI-05.3, SDS-UI-06, SDS-UI-07 reads one tag with GET /api/tags/{tagId}", async () => {
    const calls = stubFetch(() => json(200, tag));

    expect(await getTag(tagId)).toEqual({ kind: "ok", value: tag });
    expect(calls).toMatchObject([{ method: "GET", url: `/api/tags/${tagId}` }]);
  });

  it("FDS-UI-06.2, SDS-UI-06 creates a tag with POST /api/devices/{deviceId}/tags", async () => {
    const calls = stubFetch(() => json(201, tag));

    expect(await createTag(deviceId, newTag)).toEqual({ kind: "ok", value: tag });
    expect(calls).toMatchObject([{ method: "POST", url: `/api/devices/${deviceId}/tags`, body: newTag }]);
  });

  it("FDS-UI-06.9, SDS-UI-06, SDS-UI-123 creates a tag without device with POST /api/tags and no deviceId", async () => {
    const created = { ...tag, deviceId: null };
    const calls = stubFetch(() => json(201, created));

    expect(await createTagWithoutDevice(newTag)).toEqual({ kind: "ok", value: created });
    expect(calls).toMatchObject([{ method: "POST", url: "/api/tags", body: newTag }]);
    expect(calls[0].body).not.toHaveProperty("deviceId");
  });

  it("FDS-UI-06.10, SDS-UI-06, SDS-UI-126 sends deviceId null in PUT /api/tags/{tagId}", async () => {
    const calls = stubFetch(() => json(200, { ...tag, deviceId: null }));

    expect(await updateTag(tagId, { ...input, deviceId: null })).toEqual({ kind: "ok", value: { ...tag, deviceId: null } });
    expect(calls).toMatchObject([{ method: "PUT", url: `/api/tags/${tagId}`, body: { ...input, deviceId: null } }]);
  });

  it("FDS-UI-06.4, SDS-UI-06 updates a tag with PUT /api/tags/{tagId}", async () => {
    const calls = stubFetch(() => json(200, tag));

    expect(await updateTag(tagId, input)).toEqual({ kind: "ok", value: tag });
    expect(calls).toMatchObject([{ method: "PUT", url: `/api/tags/${tagId}`, body: input }]);
  });

  it("FDS-UI-07.1, SDS-UI-06 deletes a tag with DELETE /api/tags/{tagId}", async () => {
    const calls = stubFetch(() => new Response(null, { status: 204 }));

    expect(await deleteTag(tagId)).toEqual({ kind: "ok", value: undefined });
    expect(calls).toMatchObject([{ method: "DELETE", url: `/api/tags/${tagId}` }]);
  });

  it("FDS-UI-05.4, SDS-UI-09 returns notFound for a tag that does not exist", async () => {
    stubFetch(() => json(404, {}));

    expect(await getTag(tagId)).toEqual({ kind: "notFound" });
  });

  it("FDS-UI-06.6, SDS-UI-09 returns notFound when the device of a new tag does not exist", async () => {
    stubFetch(() => json(404, {}));

    expect(await createTag(deviceId, newTag)).toEqual({ kind: "notFound" });
  });

  it("FDS-UI-07.2, SDS-UI-09 returns notFound for a tag to delete that does not exist", async () => {
    stubFetch(() => json(404, {}));

    expect(await deleteTag(tagId)).toEqual({ kind: "notFound" });
  });
});
