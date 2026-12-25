import { act, cleanup, fireEvent, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, stubFetch, stubRoutes } from "@scada/ui-shared/fetchDouble";
import { device, deviceId } from "../api/testData";
import { texts } from "../texts";
import { cssOf } from "@scada/ui-shared/testCss";
import { renderAt } from "../testRender";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

describe("DeviceDetailPage", () => {
  it("FDS-UI-02.2, FDS-UI-02.4, SDS-UI-18, SDS-UI-88 shows every item of the device", async () => {
    const calls = stubRoutes({
      [`GET /api/devices/${deviceId}`]: () => json(200, { ...device, authentication: 1 }),
      [`GET /api/devices/${deviceId}/machine-description`]: () => json(404, {}),
    });

    renderAt(`/devices/${deviceId}`);

    expect(await screen.findByRole("heading", { level: 1, name: "Press 1" })).toBeTruthy();
    expect(screen.getAllByText("Press 1")).toHaveLength(2);
    for (const [item, label] of Object.entries(texts.deviceItems)) {
      if (item !== "settings") {
        expect(screen.getByText(label)).toBeTruthy();
      }
    }
    expect(screen.getByText("Injection press")).toBeTruthy();
    expect(screen.getByText("OpcUa")).toBeTruthy();
    expect(screen.getByText(texts.yes)).toBeTruthy();
    expect(screen.getByText("5000")).toBeTruthy();
    expect(screen.getByText("UserName")).toBeTruthy();
    expect(screen.getByText("opc.tcp://press-1:4840")).toBeTruthy();
    expect(calls).toMatchObject([
      { method: "GET", url: `/api/devices/${deviceId}` },
      { method: "GET", url: `/api/devices/${deviceId}/machine-description` },
    ]);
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

  it("FDS-UI-11.1, SDS-UI-46 keeps the unreachable banner when a later Machine description load gets notFound", async () => {
    let answerDescription: (response: Response) => void = () => {};
    stubFetch((call) =>
      call.url === `/api/devices/${deviceId}`
        ? Promise.reject(new TypeError("Failed to fetch"))
        : new Promise<Response>((resolve) => {
            answerDescription = resolve;
          }),
    );
    renderAt(`/devices/${deviceId}`);
    await screen.findByText(texts.configurationUnreachable);

    // A 404 reads no body, so act drains the whole late answer before it returns.
    await act(async () => answerDescription(json(404, {})));

    expect(screen.getByText(texts.configurationUnreachable)).toBeTruthy();
  });

  it("FDS-UI-11.2, SDS-UI-57 shows an error toast that the request failed on a server error", async () => {
    stubRoutes({
      [`GET /api/devices/${deviceId}`]: () => json(503, {}),
      [`GET /api/devices/${deviceId}/machine-description`]: () => json(404, {}),
    });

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
    const rows = Object.keys(texts.deviceItems).length - 1 + Object.keys(texts.settingsItems).length;
    expect(Array.from(list.children).map((child) => child.tagName)).toEqual(
      Array.from({ length: rows }).flatMap(() => ["DT", "DD"]),
    );
    expect(cssOf(list)).toContain("display: grid");
    expect(cssOf(list)).toContain("grid-template-columns: max-content 1fr");
    expect(label.classList.contains("fui-Text")).toBe(true);
    expect(cssOf(label)).toContain("var(--fontWeightSemibold)");
  });

  it("FDS-UI-02.8, SDS-UI-136, SDS-UI-139 shows each settings item with its label, and Default (<value>) for a missing item", async () => {
    const settings = JSON.stringify({ endpointUrl: "opc.tcp://press-1:4840", securityMode: "Sign", discardOldest: true });
    stubRoutes({ [`GET /api/devices/${deviceId}`]: () => json(200, { ...device, settings }) });

    renderAt(`/devices/${deviceId}`);

    await screen.findByRole("heading", { level: 1, name: device.name });
    const value = (label: string) => screen.getByText(label).closest("dt")!.nextElementSibling!.textContent;
    expect(value(texts.settingsItems.endpointUrl)).toBe("opc.tcp://press-1:4840");
    expect(value(texts.settingsItems.securityMode)).toBe("Sign");
    expect(value(texts.settingsItems.discardOldest)).toBe(texts.yes);
    expect(value(texts.settingsItems.publishingInterval)).toBe("Default (500)");
    expect(value(texts.settingsItems.securityPolicy)).toBe(texts.settingsDefault(texts.settingsNotSet));
    expect(value(texts.settingsItems.autoAcceptUntrustedCertificates)).toBe(texts.settingsDefault(texts.switchOff));
    expect(screen.queryByText(texts.deviceItems.settings)).toBeNull();
    expect(document.querySelector("pre")).toBeNull();
  });

  it("FDS-UI-02.2, FDS-UI-03.11, SDS-UI-90 falls back to the raw settings text in a monospace block for unreadable settings", async () => {
    const settings = "endpointUrl =\n  opc.tcp://press-1:4840";
    stubRoutes({ [`GET /api/devices/${deviceId}`]: () => json(200, { ...device, settings }) });

    renderAt(`/devices/${deviceId}`);

    await screen.findByRole("heading", { level: 1, name: device.name });
    const block = screen.getByText((_, element) => element?.tagName === "PRE" && element.textContent === settings);
    expect(cssOf(block)).toContain("font-family: var(--fontFamilyMonospace)");
    expect(cssOf(block)).toContain("white-space: pre-wrap");
    expect(screen.getByText(texts.deviceItems.settings)).toBeTruthy();
    expect(screen.queryByText(texts.settingsItems.endpointUrl)).toBeNull();
  });

  it("FDS-UI-02.2, FDS-UI-03.11, SDS-UI-90 shows the raw settings text of a non-OpcUa device even when it is a JSON object", async () => {
    const settings = JSON.stringify({ endpointUrl: "opc.tcp://press-1:4840", securityMode: "Sign" }, null, 2);
    stubRoutes({ [`GET /api/devices/${deviceId}`]: () => json(200, { ...device, deviceType: 2, settings }) });

    renderAt(`/devices/${deviceId}`);

    await screen.findByRole("heading", { level: 1, name: device.name });
    const block = screen.getByText((_, element) => element?.tagName === "PRE" && element.textContent === settings);
    expect(cssOf(block)).toContain("font-family: var(--fontFamilyMonospace)");
    expect(screen.getByText(texts.deviceItems.settings)).toBeTruthy();
    for (const label of Object.values(texts.settingsItems)) {
      expect(screen.queryByText(label)).toBeNull();
    }
  });
});
