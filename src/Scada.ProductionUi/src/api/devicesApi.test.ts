import { json, stubFetch } from "@scada/ui-shared/fetchDouble";
import { afterEach, describe, expect, it, vi } from "vitest";
import { getDevices } from "./devicesApi";
import { device, jobServiceUrl } from "./testData";

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("devicesApi", () => {
  it("FDS-JOB-09.13, FDS-JOB-10.3, SDS-JOB-121 lists the devices with GET /api/devices of the JobService", async () => {
    const calls = stubFetch(() => json(200, [device]));

    expect(await getDevices()).toEqual({ kind: "ok", value: [device] });
    expect(calls).toEqual([{ method: "GET", url: `${jobServiceUrl}/api/devices`, body: undefined, contentType: null }]);
  });
});
