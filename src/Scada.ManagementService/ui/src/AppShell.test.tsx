import { cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, stubRoutes } from "./api/fetchDouble";
import { device, deviceId, tag, tagId } from "./api/testData";
import { cssOf } from "./testCss";
import { renderAt } from "./testRender";
import { texts } from "./texts";

beforeEach(() => {
  stubRoutes({
    "GET /api/devices": () => json(200, [device]),
    [`GET /api/devices/${deviceId}`]: () => json(200, device),
    "GET /api/tags": () => json(200, [tag]),
    [`GET /api/tags/${tagId}`]: () => json(200, tag),
    [`GET /api/jobs?day=${today()}`]: () => json(200, []),
  });
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const tab = (name: string) => screen.getByRole("tab", { name });
const pad = (value: number) => String(value).padStart(2, "0");
const today = () => {
  const now = new Date();
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
};

describe("AppShell", () => {
  it("FDS-UI-01.1, SDS-UI-59 renders the header bar with the screen below it", async () => {
    renderAt("/tags");

    const heading = await screen.findByRole("heading", { level: 1, name: texts.tagList });
    const header = screen.getByRole("banner");
    const main = screen.getByRole("main");
    expect(main.contains(heading)).toBe(true);
    expect(header.contains(heading)).toBe(false);
    expect(header.compareDocumentPosition(main) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it("FDS-UI-01.4, FDS-UI-01.6, SDS-UI-60 shows the application title and the tabs Devices and Tags", async () => {
    renderAt("/devices");

    const header = screen.getByRole("banner");
    expect(within(header).getByText(texts.appTitle)).toBeTruthy();
    const tabs = within(within(header).getByRole("tablist")).getAllByRole("tab");
    expect(tabs).toEqual([tab(texts.tabs.devices), tab(texts.tabs.tags), tab(texts.tabs.jobs)]);
    await screen.findByRole("heading", { level: 1 });
  });

  const selections: [path: string, selected: string][] = [
    ["/devices", texts.tabs.devices],
    ["/devices/new", texts.tabs.devices],
    [`/devices/${deviceId}`, texts.tabs.devices],
    [`/devices/${deviceId}/edit`, texts.tabs.devices],
    ["/tags", texts.tabs.tags],
    ["/tags/new", texts.tabs.tags],
    ["/tags/some-tag", texts.tabs.tags],
    ["/tags/some-tag/edit", texts.tabs.tags],
  ];
  for (const [path, selected] of selections) {
    it(`FDS-UI-01.1, FDS-UI-01.6, SDS-UI-61 selects the tab ${selected} on ${path}`, async () => {
      renderAt(path);

      await screen.findByRole("heading", { level: 1 });
      const other = selected === texts.tabs.devices ? texts.tabs.tags : texts.tabs.devices;
      expect(tab(selected).getAttribute("aria-selected")).toBe("true");
      expect(tab(other).getAttribute("aria-selected")).toBe("false");
    });
  }

  it("FDS-UI-01.1, FDS-UI-01.6, SDS-UI-62 selecting a tab opens its list", async () => {
    const router = renderAt(`/devices/${deviceId}`);
    await screen.findByRole("heading", { level: 1, name: device.name });

    fireEvent.click(tab(texts.tabs.tags));

    expect(await screen.findByRole("heading", { level: 1, name: texts.tagList })).toBeTruthy();
    expect(router.state.location.pathname).toBe("/tags");

    fireEvent.click(tab(texts.tabs.devices));

    expect(await screen.findByRole("heading", { level: 1, name: texts.deviceList })).toBeTruthy();
    expect(router.state.location.pathname).toBe("/devices");
  });

  it("FDS-JOB-09.1, SDS-JOB-63, SDS-JOB-109 shows the tab Jobs after the last tab", async () => {
    renderAt("/devices");

    const tabs = within(screen.getByRole("tablist")).getAllByRole("tab");
    expect(tabs.at(-1)).toBe(tab(texts.tabs.jobs));
    await screen.findByRole("heading", { level: 1 });
  });

  it("FDS-JOB-09.1, SDS-JOB-64, SDS-JOB-109 selects the tab Jobs on /jobs", async () => {
    renderAt("/jobs");

    await screen.findByRole("heading", { level: 1, name: texts.jobList });
    expect(tab(texts.tabs.jobs).getAttribute("aria-selected")).toBe("true");
    expect(tab(texts.tabs.devices).getAttribute("aria-selected")).toBe("false");
    expect(tab(texts.tabs.tags).getAttribute("aria-selected")).toBe("false");
  });

  it("FDS-JOB-09.1, SDS-JOB-64, SDS-JOB-65, SDS-JOB-109 selecting the tab Jobs opens /jobs", async () => {
    const router = renderAt("/devices");
    await screen.findByRole("heading", { level: 1, name: texts.deviceList });

    fireEvent.click(tab(texts.tabs.jobs));

    expect(await screen.findByRole("heading", { level: 1, name: texts.jobList })).toBeTruthy();
    expect(router.state.location.pathname).toBe("/jobs");
  });

  it("FDS-UI-01.5, SDS-UI-63 header bar has a neutral background and a colorNeutralStroke2 bottom border", async () => {
    renderAt("/tags");
    await screen.findByRole("heading", { level: 1 });

    const css = cssOf(screen.getByRole("banner"));
    expect(css).toContain("background-color: var(--colorNeutralBackground2)");
    expect(css).toContain("border-bottom: var(--strokeWidthThin) solid var(--colorNeutralStroke2)");
  });

  it("FDS-UI-01.5, SDS-UI-64 content area is left-aligned, at most 1200 px wide, with XXL padding", async () => {
    renderAt("/tags");
    await screen.findByRole("heading", { level: 1 });

    const css = cssOf(screen.getByRole("main"));
    expect(css).toContain("max-width: 1200px");
    expect(css).toContain("padding-block: var(--spacingVerticalXXL)");
    expect(css).toContain("padding-inline: var(--spacingHorizontalXXL)");
    expect(css).not.toMatch(/margin[^;]*auto/);
  });

  it("FDS-UI-01.1, FDS-UI-01.7, SDS-UI-65 the root address replaces itself with the device list", async () => {
    const router = renderAt("/");

    expect(await screen.findByRole("heading", { level: 1, name: texts.deviceList })).toBeTruthy();
    await waitFor(() => expect(router.state.location.pathname).toBe("/devices"));
    expect(router.state.historyAction).toBe("REPLACE");
  });
});
