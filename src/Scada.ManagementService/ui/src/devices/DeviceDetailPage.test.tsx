import { cleanup, fireEvent, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, stubRoutes } from "../api/fetchDouble";
import { device, deviceId } from "../api/testData";
import { texts } from "../texts";
import { cssOf } from "../testCss";
import { renderAt } from "../testRender";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

describe("DeviceDetailPage", () => {
  it("FDS-UI-02.2, FDS-UI-02.4, SDS-UI-18, SDS-UI-88 shows every item of the device", async () => {
    const calls = stubRoutes({ [`GET /api/devices/${deviceId}`]: () => json(200, { ...device, authentication: 1 }) });

    renderAt(`/devices/${deviceId}`);

    expect(await screen.findByRole("heading", { level: 1, name: "Press 1" })).toBeTruthy();
    expect(screen.getAllByText("Press 1")).toHaveLength(2);
    for (const label of Object.values(texts.deviceItems)) {
      expect(screen.getByText(label)).toBeTruthy();
    }
    expect(screen.getByText("Injection press")).toBeTruthy();
    expect(screen.getByText("OpcUa")).toBeTruthy();
    expect(screen.getByText(texts.yes)).toBeTruthy();
    expect(screen.getByText("5000")).toBeTruthy();
    expect(screen.getByText("UserName")).toBeTruthy();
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
  it("FDS-UI-02.4, SDS-UI-88 shows device type and authentication by name and the enabled flag as Yes or No", async () => {
    stubRoutes({
      [`GET /api/devices/${deviceId}`]: () => json(200, { ...device, deviceType: 2, authentication: 2, isEnabled: false }),
    });

    renderAt(`/devices/${deviceId}`);

    await screen.findByRole("heading", { level: 1, name: "Press 1" });
    const value = (label: string) => screen.getByText(label).closest("dt")!.nextElementSibling!.textContent;
    expect(value(texts.deviceItems.deviceType)).toBe("Modbus");
    expect(value(texts.deviceItems.authentication)).toBe("Certificate");
    expect(value(texts.deviceItems.isEnabled)).toBe(texts.no);
  });

  it("FDS-UI-02.2, SDS-UI-69 shows the device name as title with Edit as primary and Back to devices", async () => {
    stubRoutes({
      [`GET /api/devices/${deviceId}`]: () => json(200, device),
      "GET /api/devices": () => json(200, [device]),
    });
    const router = renderAt(`/devices/${deviceId}`);

    const heading = await screen.findByRole("heading", { level: 1, name: device.name });
    const header = heading.parentElement!;
    const edit = within(header).getByRole("button", { name: texts.edit });
    const back = within(header).getByRole("button", { name: texts.backToDevices });
    expect(cssOf(edit)).toContain("var(--colorBrandBackground)");
    expect(cssOf(back)).not.toContain("var(--colorBrandBackground)");

    fireEvent.click(back);
    expect(await screen.findByRole("heading", { level: 1, name: texts.deviceList })).toBeTruthy();
    expect(router.state.location.pathname).toBe("/devices");
    router.navigate(`/devices/${deviceId}`);
    fireEvent.click(await screen.findByRole("button", { name: texts.edit }));
    expect(await screen.findByRole("heading", { level: 1, name: texts.deviceEdit })).toBeTruthy();
  });

  it("FDS-UI-02.2, SDS-UI-89 shows label and value in a two-column grid with semibold labels", async () => {
    stubRoutes({ [`GET /api/devices/${deviceId}`]: () => json(200, device) });

    renderAt(`/devices/${deviceId}`);

    await screen.findByRole("heading", { level: 1, name: device.name });
    const label = screen.getByText(texts.deviceItems.description);
    const list = label.closest("dl")!;
    expect(Array.from(list.children).map((child) => child.tagName)).toEqual(
      Object.keys(texts.deviceItems).flatMap(() => ["DT", "DD"]),
    );
    expect(cssOf(list)).toContain("display: grid");
    expect(cssOf(list)).toContain("grid-template-columns: max-content 1fr");
    expect(label.classList.contains("fui-Text")).toBe(true);
    expect(cssOf(label)).toContain("var(--fontWeightSemibold)");
  });

  it("FDS-UI-02.2, SDS-UI-90 shows the settings in a monospace block that keeps line breaks", async () => {
    const settings = '{\n  "endpointUrl": "opc.tcp://press-1:4840"\n}';
    stubRoutes({ [`GET /api/devices/${deviceId}`]: () => json(200, { ...device, settings }) });

    renderAt(`/devices/${deviceId}`);

    await screen.findByRole("heading", { level: 1, name: device.name });
    const block = screen.getByText((_, element) => element?.tagName === "PRE" && element.textContent === settings);
    expect(cssOf(block)).toContain("font-family: var(--fontFamilyMonospace)");
    expect(cssOf(block)).toContain("white-space: pre-wrap");
  });
});
