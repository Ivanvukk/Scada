import { cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, stubRoutes } from "@scada/ui-shared/fetchDouble";
import { device } from "../api/testData";
import type { DeviceDto } from "../api/types";
import { texts } from "../texts";
import { cssOf } from "@scada/ui-shared/testCss";
import { renderAt } from "../testRender";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const named = (name: string, index = 0): DeviceDto => ({ ...device, id: `id-${index}-${name}`, name });

/** Names in the body rows of the grid, top to bottom. */
async function shownNames(): Promise<string[]> {
  const grid = await screen.findByRole("grid");
  return within(grid)
    .getAllByRole("link")
    .map((link) => link.textContent ?? "");
}

describe("DeviceListPage", () => {
  it("FDS-UI-02.1, FDS-UI-02.4, SDS-UI-14, SDS-UI-87 shows name, device type name, and enabled flag in a DataGrid", async () => {
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device, { ...named("Press 2", 2), deviceType: 0, isEnabled: false }]),
    });

    renderAt("/devices");

    const grid = await screen.findByRole("grid");
    const rows = within(grid).getAllByRole("row");
    expect(within(rows[0]).getByText(texts.deviceItems.name)).toBeTruthy();
    expect(within(rows[0]).getByText(texts.deviceItems.deviceType)).toBeTruthy();
    expect(within(rows[0]).getByText(texts.deviceItems.isEnabled)).toBeTruthy();
    expect(within(rows[1]).getByText("Press 1")).toBeTruthy();
    expect(within(rows[1]).getByText("OpcUa")).toBeTruthy();
    expect(within(rows[1]).getByText(texts.yes)).toBeTruthy();
    expect(within(rows[2]).getByText("Simulator")).toBeTruthy();
    expect(within(rows[2]).getByText(texts.no)).toBeTruthy();
    expect(calls).toMatchObject([{ method: "GET", url: "/api/devices" }]);
  });

  it("FDS-UI-02.5, SDS-UI-15 sorts the devices by name with an ordinal comparison", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, ["b", "B", "a", "Z", "Ä"].map(named)) });

    renderAt("/devices");

    expect(await shownNames()).toEqual(["B", "Z", "a", "b", "Ä"]);
  });

  it("FDS-UI-02.6, SDS-UI-16 shows 100 devices per page with previous and next buttons", async () => {
    const devices = Array.from({ length: 250 }, (_, i) => named(`D${String(i).padStart(3, "0")}`, i));
    stubRoutes({ "GET /api/devices": () => json(200, devices) });
    renderAt("/devices");
    const previous = () => screen.getByRole("button", { name: texts.previousPage });
    const next = () => screen.getByRole("button", { name: texts.nextPage });

    let names = await shownNames();
    expect(names).toHaveLength(100);
    expect(names[0]).toBe("D000");
    expect(previous()).toHaveProperty("disabled", true);

    fireEvent.click(next());
    names = await shownNames();
    expect(names).toHaveLength(100);
    expect(names[0]).toBe("D100");

    fireEvent.click(next());
    names = await shownNames();
    expect(names).toHaveLength(50);
    expect(names[0]).toBe("D200");
    expect(next()).toHaveProperty("disabled", true);

    fireEvent.click(previous());
    expect((await shownNames())[0]).toBe("D100");
  });

  it("FDS-UI-02.7, SDS-UI-17 shows that no device is stored for an empty list", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, []) });

    renderAt("/devices");

    expect(await screen.findByText(texts.noDeviceStored)).toBeTruthy();
    expect(screen.queryByRole("grid")).toBeNull();
  });

  it("FDS-UI-04.3, SDS-UI-24 asks for confirmation naming the device before it sends the delete", async () => {
    const calls = stubRoutes({ "GET /api/devices": () => json(200, [device]) });
    renderAt("/devices");

    fireEvent.click(await screen.findByRole("button", { name: texts.delete }));

    const dialog = await screen.findByRole("dialog");
    expect(within(dialog).getByText(texts.deleteDeviceQuestion("Press 1"))).toBeTruthy();
    expect(calls.filter((call) => call.method === "DELETE")).toEqual([]);

    fireEvent.click(within(dialog).getByRole("button", { name: texts.cancel }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(calls.filter((call) => call.method === "DELETE")).toEqual([]);
  });

  it("FDS-UI-04.1, FDS-UI-04.3, SDS-UI-24 sends DELETE after confirmation and reloads the list without the device", async () => {
    let stored = [device, named("Press 2", 2)];
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, stored),
      [`DELETE /api/devices/${device.id}`]: () => {
        stored = stored.filter((d) => d.id !== device.id);
        return new Response(null, { status: 204 });
      },
    });
    renderAt("/devices");
    await screen.findByText("Press 1");

    fireEvent.click(screen.getAllByRole("button", { name: texts.delete })[0]);
    fireEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: texts.delete }));

    await waitFor(() => expect(screen.queryByText("Press 1")).toBeNull());
    expect(await shownNames()).toEqual(["Press 2"]);
    expect(calls.map((call) => `${call.method} ${call.url}`)).toEqual([
      "GET /api/devices",
      `DELETE /api/devices/${device.id}`,
      "GET /api/devices",
    ]);
  });

  it("FDS-UI-04.2, SDS-UI-25 shows that the device does not exist when the delete result is notFound", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`DELETE /api/devices/${device.id}`]: () => json(404, {}),
    });
    renderAt("/devices");

    fireEvent.click(await screen.findByRole("button", { name: texts.delete }));
    fireEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: texts.delete }));

    expect(await screen.findByText(texts.deviceNotFound)).toBeTruthy();
  });

  it("FDS-UI-07.3, SDS-UI-40 a device delete sends no tag request", async () => {
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`DELETE /api/devices/${device.id}`]: () => new Response(null, { status: 204 }),
    });
    renderAt("/devices");

    fireEvent.click(await screen.findByRole("button", { name: texts.delete }));
    fireEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: texts.delete }));

    await waitFor(() => expect(calls).toHaveLength(3));
    expect(calls.filter((call) => call.url.includes("/tags"))).toEqual([]);
  });

  it("FDS-UI-11.1, SDS-UI-46 shows that the configuration cannot be reached when the list load gets no response", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.reject(new TypeError("Failed to fetch"))));

    renderAt("/devices");

    expect(await screen.findByText(texts.configurationUnreachable)).toBeTruthy();
  });

  it("FDS-UI-11.2, SDS-UI-57, SDS-UI-58 shows an error toast that the request failed on a server error", async () => {
    stubRoutes({ "GET /api/devices": () => json(500, {}) });

    renderAt("/devices");

    expect(await screen.findByText(texts.requestFailed)).toBeTruthy();
  });

  it("FDS-UI-11.3, SDS-UI-57 shows an error toast for a delete status that no other line maps", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`DELETE /api/devices/${device.id}`]: () => json(409, {}),
    });
    renderAt("/devices");

    fireEvent.click(await screen.findByRole("button", { name: texts.delete }));
    fireEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: texts.delete }));

    expect(await screen.findByText(texts.requestFailed)).toBeTruthy();
  });
  it("FDS-UI-02.1, SDS-UI-68 shows the title Devices with the primary action New device in the page header", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device]) });

    renderAt("/devices");

    const heading = await screen.findByRole("heading", { level: 1, name: texts.deviceList });
    const button = within(heading.parentElement!).getByRole("button", { name: texts.deviceNew });
    expect(cssOf(button)).toContain("var(--colorBrandBackground)");
  });

  it("FDS-UI-03.1, SDS-UI-76 New device opens the type picker and a choice opens the form with the type", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device]) });
    const router = renderAt("/devices");

    fireEvent.click(await screen.findByRole("button", { name: texts.deviceNew }));
    const dialog = await screen.findByRole("dialog");
    fireEvent.click(within(dialog).getByText("Modbus"));

    expect(await screen.findByRole("heading", { level: 1, name: texts.deviceNew })).toBeTruthy();
    expect(router.state.location.pathname).toBe("/devices/new");
    expect(router.state.location.search).toBe("?type=2");
    expect(screen.getByLabelText(texts.deviceItems.deviceType).textContent).toContain("Modbus");
  });

  it("FDS-UI-03.1, SDS-UI-76 Cancel in the type picker stays on the list", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device]) });
    const router = renderAt("/devices");

    fireEvent.click(await screen.findByRole("button", { name: texts.deviceNew }));
    fireEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: texts.cancel }));

    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(router.state.location.pathname).toBe("/devices");
    expect(screen.getByRole("heading", { level: 1, name: texts.deviceList })).toBeTruthy();
  });
});
