import { cleanup, screen } from "@testing-library/react";
import { json, stubRoutes } from "@scada/ui-shared/fetchDouble";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { device, jobServiceUrl } from "./api/testData";
import { renderAt } from "./testRender";
import { texts } from "./texts";

beforeEach(() => {
  // Only Date is faked and keeps running, so the local date is 2026-12-24 and Fluent's timing works.
  vi.useFakeTimers({ toFake: ["Date"], shouldAdvanceTime: true });
  vi.setSystemTime(new Date(2026, 11, 24, 10, 0, 0));
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe("JobService errors", () => {
  it("FDS-PUI-02.1, SDS-PUI-11, SDS-PUI-18, SDS-PUI-21 shows the JobService unreachable banner when a fetch fails", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.reject(new TypeError("Failed to fetch"))));

    renderAt("/");

    expect(await screen.findByText(texts.jobServiceUnreachable)).toBeTruthy();
    expect(screen.queryByText(texts.requestFailed)).toBeNull();
  });

  it("FDS-PUI-02.2, SDS-PUI-11, SDS-PUI-19, SDS-PUI-21 shows the request failed toast for a 500 answer", async () => {
    stubRoutes({
      [`GET ${jobServiceUrl}/api/devices`]: () => json(200, [device]),
      [`GET ${jobServiceUrl}/api/jobs?day=2026-12-24`]: () => json(500, {}),
    });

    renderAt("/");

    expect(await screen.findByText(texts.requestFailed)).toBeTruthy();
    expect(screen.queryByText(texts.jobServiceUnreachable)).toBeNull();
  });
});
