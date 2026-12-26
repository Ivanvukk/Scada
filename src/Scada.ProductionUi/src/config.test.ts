import { json, stubFetch } from "@scada/ui-shared/fetchDouble";
import { afterEach, describe, expect, it, vi } from "vitest";
import { getJobs } from "./api/jobsApi";
import { getLatestAlarms, getLatestEvents } from "./api/recordsApi";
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

  it("SDS-MLD-78, SDS-MLD-79, SDS-MLD-89 prefixes event and alarm requests with their service addresses", async () => {
    stubFetch(() => json(200, { eventServiceUrl: "https://events.site.example", alarmServiceUrl: "https://alarms.site.example" }));
    await loadConfig();

    const calls = stubFetch(() => json(200, []));
    await getLatestEvents("d 1");
    await getLatestAlarms("d 1");

    expect(calls.map((call) => call.url)).toEqual([
      "https://events.site.example/api/events/latest?deviceId=d%201&limit=10",
      "https://alarms.site.example/api/alarms/latest?deviceId=d%201&limit=10",
    ]);
  });
});
