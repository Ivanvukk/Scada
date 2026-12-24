import { afterEach, describe, expect, it, vi } from "vitest";
import { json, stubFetch } from "@scada/ui-shared/fetchDouble";
import { createJob, deleteJob, getJobs, getRecipes, sendDay, sendJob, updateJob } from "./jobsApi";
import { deviceId, job, jobId, jobServiceUrl } from "./testData";
import type { JobInput } from "./types";

afterEach(() => {
  vi.unstubAllGlobals();
});

const { id: _id, sendState: _state, sentAt: _sentAt, sendFailureReason: _reason, ...input } = job;
const body: JobInput = input;

describe("jobsApi", () => {
  it("FDS-JOB-09.2, SDS-JOB-66, SDS-JOB-110 lists the jobs of a day with GET /api/jobs?day=", async () => {
    const calls = stubFetch(() => json(200, [job]));

    expect(await getJobs("2026-12-24")).toEqual({ kind: "ok", value: [job] });
    expect(calls).toEqual([{ method: "GET", url: `${jobServiceUrl}/api/jobs?day=2026-12-24`, body: undefined, contentType: null }]);
  });

  it("FDS-JOB-10.4, SDS-JOB-66, SDS-JOB-110 creates a job with POST /api/jobs", async () => {
    const calls = stubFetch(() => json(201, job));

    expect(await createJob(body)).toEqual({ kind: "ok", value: job });
    expect(calls).toMatchObject([{ method: "POST", url: `${jobServiceUrl}/api/jobs`, body }]);
  });

  it("FDS-JOB-10.7, SDS-JOB-66, SDS-JOB-110 changes a job with PUT /api/jobs/{id}", async () => {
    const calls = stubFetch(() => json(200, job));

    expect(await updateJob(jobId, body)).toEqual({ kind: "ok", value: job });
    expect(calls).toMatchObject([{ method: "PUT", url: `${jobServiceUrl}/api/jobs/${jobId}`, body }]);
  });

  it("FDS-JOB-10.10, SDS-JOB-66, SDS-JOB-110 deletes a job with DELETE /api/jobs/{id}", async () => {
    const calls = stubFetch(() => new Response(null, { status: 204 }));

    expect(await deleteJob(jobId)).toEqual({ kind: "ok", value: undefined });
    expect(calls).toEqual([{ method: "DELETE", url: `${jobServiceUrl}/api/jobs/${jobId}`, body: undefined, contentType: null }]);
  });

  it("FDS-JOB-10.12, SDS-JOB-66, SDS-JOB-110 sends a job with POST /api/jobs/{id}/send and no body", async () => {
    const calls = stubFetch(() => json(200, { ...job, sendState: 1 }));

    expect(await sendJob(jobId)).toEqual({ kind: "ok", value: { ...job, sendState: 1 } });
    expect(calls).toEqual([{ method: "POST", url: `${jobServiceUrl}/api/jobs/${jobId}/send`, body: undefined, contentType: null }]);
  });

  it("FDS-JOB-11.2, SDS-JOB-150, SDS-JOB-162 sends a day with POST /api/jobs/send-day?day= and no body", async () => {
    const calls = stubFetch(() => new Response(null, { status: 200 }));

    expect(await sendDay("2026-12-24")).toEqual({ kind: "ok", value: undefined });
    expect(calls).toEqual([
      { method: "POST", url: `${jobServiceUrl}/api/jobs/send-day?day=2026-12-24`, body: undefined, contentType: null },
    ]);
  });

  it("FDS-JOB-12.4, SDS-JOB-153, SDS-JOB-163 reads the recipes of a device with GET /api/devices/{id}/recipes", async () => {
    const recipes = [{ name: "R-1", description: "Recipe 1" }];
    const calls = stubFetch(() => json(200, recipes));

    expect(await getRecipes(deviceId)).toEqual({ kind: "ok", value: recipes });
    expect(calls).toEqual([
      { method: "GET", url: `${jobServiceUrl}/api/devices/${deviceId}/recipes`, body: undefined, contentType: null },
    ]);
  });

  it("FDS-JOB-12.7, SDS-JOB-153, SDS-JOB-163 maps 502 of the recipes to serverError", async () => {
    stubFetch(() => new Response(null, { status: 502 }));

    expect(await getRecipes(deviceId)).toEqual({ kind: "serverError" });
  });
});
