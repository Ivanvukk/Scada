import { json, stubFetch } from "@scada/ui-shared/fetchDouble";
import { afterEach, describe, expect, it, vi } from "vitest";
import { getJobs } from "./api/jobsApi";
import { loadConfig } from "./config";

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("config", () => {
  it("FDS-PUI-01.1, FDS-PUI-02.1, SDS-PUI-04, SDS-PUI-11, SDS-PUI-22 reads jobServiceUrl from /config.json and prefixes every request with it", async () => {
    const configCalls = stubFetch(() => json(200, { jobServiceUrl: "https://jobs.site.example:9443" }));

    await loadConfig();

    expect(configCalls.map((call) => [call.method, call.url])).toEqual([["GET", "/config.json"]]);
    const calls = stubFetch(() => json(200, []));
    await getJobs("2026-12-24");
    expect(calls.map((call) => call.url)).toEqual(["https://jobs.site.example:9443/api/jobs?day=2026-12-24"]);
  });
});
