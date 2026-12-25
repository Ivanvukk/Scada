import { afterEach, describe, expect, it, vi } from "vitest";
import { json, stubFetch } from "@scada/ui-shared/fetchDouble";
import { getMachineDescription } from "./machineDescriptionApi";
import { deviceId } from "./testData";
import type { MachineDescriptionDto } from "./types";

afterEach(() => {
  vi.unstubAllGlobals();
});

const description: MachineDescriptionDto = {
  reportTime: "2026-12-21T09:30:00Z",
  content: { deviceId, timestamp: "2026-12-21T09:30:00Z", profile: 1, facets: [], interfaces: [] },
};

describe("machineDescriptionApi", () => {
  it("FDS-UI-12.11, SDS-UI-171, SDS-UI-141 reads the Machine description with GET /api/devices/{deviceId}/machine-description", async () => {
    const calls = stubFetch(() => json(200, description));

    expect(await getMachineDescription(deviceId)).toEqual({ kind: "ok", value: description });
    expect(calls).toMatchObject([{ method: "GET", url: `/api/devices/${deviceId}/machine-description` }]);
  });

  it("FDS-UI-12.6, SDS-UI-171 returns notFound for a device without a Machine description", async () => {
    stubFetch(() => json(404, {}));

    expect(await getMachineDescription(deviceId)).toEqual({ kind: "notFound" });
  });
});
