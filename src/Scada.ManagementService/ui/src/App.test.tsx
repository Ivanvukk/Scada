import { cleanup, render, screen } from "@testing-library/react";
import { createMemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, stubRoutes } from "@scada/ui-shared/fetchDouble";
import { device, deviceId, tag, tagId } from "./api/testData";
import { App } from "./App";
import { routes } from "./routes";
import { texts } from "./texts";

const screens: [path: string, title: string][] = [
  ["/devices", texts.deviceList],
  ["/devices/new", texts.deviceNew],
  [`/devices/${deviceId}`, device.name],
  [`/devices/${deviceId}/edit`, texts.deviceEdit],
  ["/tags", texts.tagList],
  ["/tags/new", texts.tagNew],
  [`/tags/${tagId}`, tag.name],
  [`/tags/${tagId}/edit`, texts.tagEdit],
];

function renderAt(path: string) {
  return render(<App router={createMemoryRouter(routes, { initialEntries: [path] })} />);
}

describe("App", () => {
  beforeEach(() => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`GET /api/devices/${deviceId}`]: () => json(200, device),
      "GET /api/tags": () => json(200, [tag]),
      [`GET /api/tags/${tagId}`]: () => json(200, tag),
    });
  });

  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
  });

  for (const [path, title] of screens) {
    it(`FDS-UI-01.1, FDS-UI-01.4, SDS-UI-04, SDS-UI-50 route ${path} shows the ${title} screen`, async () => {
      renderAt(path);

      expect(await screen.findByRole("heading", { level: 1, name: title })).toBeTruthy();
    });
  }

  it("FDS-UI-01.5, SDS-UI-51, SDS-UI-54 wraps the routes in one FluentProvider with the gray theme", async () => {
    const { container } = renderAt("/devices");

    const heading = await screen.findByRole("heading", { level: 1 });
    const providers = container.querySelectorAll(".fui-FluentProvider");
    expect(providers).toHaveLength(1);
    expect(providers[0].contains(heading)).toBe(true);
    const themeCss = Array.from(document.styleSheets)
      .flatMap((sheet) => Array.from(sheet.cssRules, (rule) => rule.cssText))
      .join("\n");
    expect(themeCss).toContain("--colorBrandBackground: #5c5c5c");
  });
});
