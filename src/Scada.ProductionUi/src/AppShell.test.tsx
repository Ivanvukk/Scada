import { cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { json, stubRoutes } from "@scada/ui-shared/fetchDouble";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { device, job, jobServiceUrl, tagServiceUrl } from "./api/testData";
import { renderAt } from "./testRender";
import { texts } from "./texts";

beforeEach(() => {
  // Only Date is faked and keeps running, so the local date is 2026-12-24 and Fluent's timing works.
  vi.useFakeTimers({ toFake: ["Date"], shouldAdvanceTime: true });
  vi.setSystemTime(new Date(2026, 11, 24, 10, 0, 0));
  localStorage.clear();
  stubRoutes({
    [`GET ${jobServiceUrl}/api/devices`]: () => json(200, [device]),
    [`GET ${jobServiceUrl}/api/jobs?day=2026-12-24`]: () => json(200, [job]),
    [`GET ${tagServiceUrl}/api/tags`]: () => json(200, []),
    [`GET ${tagServiceUrl}/api/devices`]: () => json(200, [e77Device]),
    [`GET ${tagServiceUrl}/api/devices/${e77Device.id}/machine-description`]: () => json(404, {}),
  });
});

const e77Device = { id: "0193a2b4-0000-7000-8000-000000000077", name: "Moulding 1" };

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

const selected = (name: string) => screen.getByRole("tab", { name }).getAttribute("aria-selected");

describe("AppShell", () => {
  it("FDS-PUI-01.2, FDS-PUI-01.5, FDS-PUI-01.6, FDS-JOB-09.1, SDS-PUI-07, SDS-PUI-20, SDS-PUI-29, SDS-JOB-63, SDS-JOB-109 shows the title and the tabs Jobs, Tag watch, and Moulding", async () => {
    renderAt("/");

    const header = screen.getByRole("banner");
    expect(within(header).getByText(texts.appTitle)).toBeTruthy();
    const tabs = within(within(header).getByRole("tablist")).getAllByRole("tab");
    expect(tabs).toEqual([
      screen.getByRole("tab", { name: texts.tabs.jobs }),
      screen.getByRole("tab", { name: texts.tabs.tagWatch }),
      screen.getByRole("tab", { name: texts.tabs.moulding }),
    ]);
    await screen.findByText(job.jobName);
  });

  it("FDS-PUI-01.2, FDS-JOB-09.1, SDS-PUI-20, SDS-PUI-25, SDS-JOB-64, SDS-JOB-109 selects the tab Jobs on the path /", async () => {
    renderAt("/");

    expect(selected(texts.tabs.jobs)).toBe("true");
    expect(selected(texts.tabs.tagWatch)).toBe("false");
    await screen.findByText(job.jobName);
  });

  it("FDS-PUI-01.5, SDS-PUI-20, SDS-PUI-25, SDS-PUI-26 selects the tab Tag watch and shows the Tag watch view on /tag-watch", async () => {
    renderAt("/tag-watch");

    expect(selected(texts.tabs.tagWatch)).toBe("true");
    expect(selected(texts.tabs.jobs)).toBe("false");
    expect(screen.getByRole("main").contains(await screen.findByText(texts.noWatchedTags))).toBe(true);
  });

  it("FDS-PUI-01.2, FDS-PUI-01.5, SDS-PUI-20, SDS-PUI-25 navigates between the views on tab selection", async () => {
    const router = renderAt("/");
    await screen.findByText(job.jobName);

    fireEvent.click(screen.getByRole("tab", { name: texts.tabs.tagWatch }));
    await screen.findByText(texts.noWatchedTags);
    expect(router.state.location.pathname).toBe("/tag-watch");
    await waitFor(() => expect(selected(texts.tabs.tagWatch)).toBe("true"));

    fireEvent.click(screen.getByRole("tab", { name: texts.tabs.jobs }));
    await screen.findByText(job.jobName);
    expect(router.state.location.pathname).toBe("/");
  });

  it("FDS-PUI-01.6, SDS-PUI-25, SDS-PUI-27, SDS-PUI-28, SDS-PUI-29 selects the tab Moulding and shows the Moulding view on /moulding", async () => {
    renderAt("/moulding");

    expect(selected(texts.tabs.moulding)).toBe("true");
    expect(selected(texts.tabs.jobs)).toBe("false");
    expect(selected(texts.tabs.tagWatch)).toBe("false");
    expect(screen.getByRole("main").contains(await screen.findByRole("link", { name: e77Device.name }))).toBe(true);
  });

  it("FDS-PUI-01.6, SDS-PUI-28, SDS-PUI-29 selects the tab Moulding on a faceplate path", async () => {
    renderAt(`/moulding/${e77Device.id}`);

    expect(selected(texts.tabs.moulding)).toBe("true");
    expect(await screen.findByRole("heading", { level: 1, name: e77Device.name })).toBeTruthy();
  });

  it("FDS-PUI-01.6, SDS-PUI-25, SDS-PUI-29 navigates to the Moulding view on tab selection", async () => {
    const router = renderAt("/");
    await screen.findByText(job.jobName);

    fireEvent.click(screen.getByRole("tab", { name: texts.tabs.moulding }));

    await screen.findByRole("link", { name: e77Device.name });
    expect(router.state.location.pathname).toBe("/moulding");
  });

  it("FDS-PUI-01.4, SDS-PUI-08, SDS-PUI-20, SDS-JOB-65 opens the jobs view at / below the header bar", async () => {
    renderAt("/");

    const heading = await screen.findByRole("heading", { level: 1, name: texts.jobList });
    expect(screen.getByRole("main").contains(heading)).toBe(true);
    expect(await screen.findByText(job.jobName)).toBeTruthy();
  });
});
