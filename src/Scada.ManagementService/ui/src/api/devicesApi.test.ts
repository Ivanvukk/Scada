import { afterEach, describe, expect, it, vi } from "vitest";
import { createDevice, deleteDevice, getDevice, getDevices, updateDevice } from "./devicesApi";
import { json, stubFetch } from "@scada/ui-shared/fetchDouble";
import { device, deviceId } from "./testData";

afterEach(() => {
  vi.unstubAllGlobals();
});

const { id: _id, ...input } = device;

describe("devicesApi", () => {
  it("FDS-UI-01.1, FDS-UI-02.1, SDS-UI-05 lists devices with GET /api/devices", async () => {
    const calls = stubFetch(() => json(200, [device]));

    expect(await getDevices()).toEqual({ kind: "ok", value: [device] });
    expect(calls).toMatchObject([{ method: "GET", url: "/api/devices" }]);
  });

  it("FDS-UI-02.2, SDS-UI-05, SDS-UI-07 reads one device with GET /api/devices/{deviceId}", async () => {
    const calls = stubFetch(() => json(200, device));

    const result = await getDevice(deviceId);

    expect(result).toEqual({ kind: "ok", value: device });
    expect(calls).toMatchObject([{ method: "GET", url: `/api/devices/${deviceId}` }]);
  });

  it("FDS-UI-03.2, SDS-UI-05 creates a device with POST /api/devices", async () => {
    const calls = stubFetch(() => json(201, device));

    expect(await createDevice(input)).toEqual({ kind: "ok", value: device });
    expect(calls).toMatchObject([{ method: "POST", url: "/api/devices", body: input }]);
  });

  it("FDS-UI-03.4, SDS-UI-05 updates a device with PUT /api/devices/{deviceId}", async () => {
    const calls = stubFetch(() => json(200, device));

    expect(await updateDevice(deviceId, input)).toEqual({ kind: "ok", value: device });
    expect(calls).toMatchObject([{ method: "PUT", url: `/api/devices/${deviceId}`, body: input }]);
  });

  it("FDS-UI-04.1, SDS-UI-05 deletes a device with DELETE /api/devices/{deviceId}", async () => {
    const calls = stubFetch(() => new Response(null, { status: 204 }));

    expect(await deleteDevice(deviceId)).toEqual({ kind: "ok", value: undefined });
    expect(calls).toMatchObject([{ method: "DELETE", url: `/api/devices/${deviceId}` }]);
  });

  it("FDS-UI-02.3, SDS-UI-09 returns notFound for a device that does not exist", async () => {
    stubFetch(() => json(404, {}));

    expect(await getDevice(deviceId)).toEqual({ kind: "notFound" });
  });

  it("FDS-UI-04.2, SDS-UI-09 returns notFound for a device to delete that does not exist", async () => {
    stubFetch(() => json(404, {}));

    expect(await deleteDevice(deviceId)).toEqual({ kind: "notFound" });
  });
});
