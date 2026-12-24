import { cleanup, screen, within } from "@testing-library/react";
import { json, stubRoutes } from "@scada/ui-shared/fetchDouble";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { device, job, jobServiceUrl } from "./api/testData";
import { renderAt } from "./testRender";
import { texts } from "./texts";

beforeEach(() => {
  // Only Date is faked and keeps running, so the local date is 2026-12-24 and Fluent's timing works.
  vi.useFakeTimers({ toFake: ["Date"], shouldAdvanceTime: true });
  vi.setSystemTime(new Date(2026, 11, 24, 10, 0, 0));
  stubRoutes({
    [`GET ${jobServiceUrl}/api/devices`]: () => json(200, [device]),
    [`GET ${jobServiceUrl}/api/jobs?day=2026-12-24`]: () => json(200, [job]),
  });
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe("AppShell", () => {
  it("FDS-PUI-01.2, FDS-PUI-01.3, FDS-JOB-09.1, SDS-PUI-07, SDS-PUI-20, SDS-JOB-63, SDS-JOB-109 shows the title and the single tab Jobs", async () => {
    renderAt("/");

    const header = screen.getByRole("banner");
    expect(within(header).getByText(texts.appTitle)).toBeTruthy();
    const tabs = within(within(header).getByRole("tablist")).getAllByRole("tab");
    expect(tabs.map((tab) => tab.textContent)).toEqual([texts.tabs.jobs]);
    await screen.findByText(job.jobName);
  });

  it("FDS-PUI-01.2, FDS-JOB-09.1, SDS-PUI-20, SDS-JOB-64, SDS-JOB-109 selects the tab Jobs on the path /", async () => {
    renderAt("/");

    expect(screen.getByRole("tab", { name: texts.tabs.jobs }).getAttribute("aria-selected")).toBe("true");
    await screen.findByText(job.jobName);
  });

  it("FDS-PUI-01.4, SDS-PUI-08, SDS-PUI-20, SDS-JOB-65 opens the jobs view at / below the header bar", async () => {
    renderAt("/");

    const heading = await screen.findByRole("heading", { level: 1, name: texts.jobList });
    expect(screen.getByRole("main").contains(heading)).toBe(true);
    expect(await screen.findByText(job.jobName)).toBeTruthy();
  });
});
