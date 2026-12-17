import { cleanup, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, stubRoutes } from "../api/fetchDouble";
import { device, deviceId } from "../api/testData";
import { texts } from "../texts";
import { renderAt } from "../testRender";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

describe("DeviceDetailPage", () => {
  it("FDS-UI-02.2, SDS-UI-18 shows every item of the device", async () => {
    const calls = stubRoutes({ [`GET /api/devices/${deviceId}`]: () => json(200, { ...device, authentication: 1 }) });

    renderAt(`/devices/${deviceId}`);

    expect(await screen.findByText("Press 1")).toBeTruthy();
    for (const label of Object.values(texts.deviceItems)) {
      expect(screen.getByText(label)).toBeTruthy();
    }
    expect(screen.getByText("Injection press")).toBeTruthy();
    expect(screen.getByText("OpcUa")).toBeTruthy();
    expect(screen.getByText(texts.yes)).toBeTruthy();
    expect(screen.getByText("5000")).toBeTruthy();
    expect(screen.getByText("1")).toBeTruthy();
    expect(screen.getByText(device.settings)).toBeTruthy();
    expect(calls).toMatchObject([{ method: "GET", url: `/api/devices/${deviceId}` }]);
  });

  it("FDS-UI-02.3, SDS-UI-18 shows that the device does not exist on notFound", async () => {
    stubRoutes({ [`GET /api/devices/${deviceId}`]: () => json(404, {}) });

    renderAt(`/devices/${deviceId}`);

    expect(await screen.findByText(texts.deviceNotFound)).toBeTruthy();
  });

  it("FDS-UI-11.1, SDS-UI-46 shows that the configuration cannot be reached when the device load gets no response", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.reject(new TypeError("Failed to fetch"))));

    renderAt(`/devices/${deviceId}`);

    expect(await screen.findByText(texts.configurationUnreachable)).toBeTruthy();
  });

  it("FDS-UI-11.2, SDS-UI-57 shows an error toast that the request failed on a server error", async () => {
    stubRoutes({ [`GET /api/devices/${deviceId}`]: () => json(503, {}) });

    renderAt(`/devices/${deviceId}`);

    expect(await screen.findByText(texts.requestFailed)).toBeTruthy();
  });
});
