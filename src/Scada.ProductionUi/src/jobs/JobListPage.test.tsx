import { act, cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { formatLocalTime } from "@scada/ui-shared";
import { json, stubFetch as stubAnyFetch, type FetchCall } from "@scada/ui-shared/fetchDouble";
import type { TagDto, TagValueDto } from "../api/tagsApi";
import { device, deviceId, job, jobId, jobServiceUrl, tagServiceUrl } from "../api/testData";
import type { JobQueueDto } from "../api/jobQueuesApi";
import type { JobDto } from "../api/types";
import { renderAt } from "../testRender";
import { texts } from "../texts";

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

const devicesUrl = `${jobServiceUrl}/api/devices`;
const jobsUrl = `${jobServiceUrl}/api/jobs`;
const jobsOf = (day: string) => `GET ${jobsUrl}?day=${day}`;
const queuesUrl = `${jobServiceUrl}/api/job-queues`;
/** Answers with the handler, and with no job queue unless the test gives some. */
const stubFetch = (handler: (call: FetchCall) => Response | Promise<Response>, queues: () => JobQueueDto[] = () => []) =>
  stubAnyFetch((call) => (call.method === "GET" && call.url === queuesUrl ? json(200, queues()) : handler(call)));
const stubRoutes = (table: Record<string, () => Response>) =>
  stubFetch((call) => table[`${call.method} ${call.url}`]?.() ?? new Response("no test response", { status: 599 }));
const jobCalls = (calls: FetchCall[]) => calls.filter((call) => call.url.startsWith(`${jobsUrl}?`));
const dayInput = () => screen.getByLabelText(texts.jobDay, { selector: "input" }) as HTMLInputElement;
const button = (name: string) => screen.getByRole("button", { name });
const zone = Intl.DateTimeFormat().resolvedOptions().timeZone;

/** A promise that the test resolves by hand. */
function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((done) => {
    resolve = done;
  });
  return { promise, resolve };
}

describe("JobListPage", () => {
  it("FDS-JOB-09.2, SDS-JOB-69, SDS-JOB-105 shows the jobs of today first", async () => {
    const calls = stubRoutes({
      [`GET ${devicesUrl}`]: () => json(200, [device]),
      [jobsOf("2026-12-24")]: () => json(200, [job]),
    });

    renderAt("/");

    expect(await screen.findByText(job.jobName)).toBeTruthy();
    expect(dayInput().value).toBe("2026-12-24");
    expect(jobCalls(calls).map((call) => call.url)).toEqual([`${jobsUrl}?day=2026-12-24`]);
  });

  it("FDS-JOB-09.4, FDS-JOB-09.5, FDS-JOB-09.6, FDS-JOB-09.7, SDS-JOB-71, SDS-JOB-105 navigates the days", async () => {
    const calls = stubRoutes({
      [`GET ${devicesUrl}`]: () => json(200, [device]),
      [jobsOf("2026-12-24")]: () => json(200, []),
      [jobsOf("2026-12-23")]: () => json(200, []),
      [jobsOf("2026-03-01")]: () => json(200, []),
      [jobsOf("2026-02-28")]: () => json(200, [{ ...job, plannedDay: "2026-02-28" }]),
    });
    renderAt("/");
    await screen.findByText(texts.noJobs);

    fireEvent.click(button(texts.previousDay));
    await waitFor(() => expect(dayInput().value).toBe("2026-12-23"));
    await screen.findByText(texts.noJobs);
    fireEvent.change(dayInput(), { target: { value: "2026-03-01" } });
    await waitFor(() => expect(jobCalls(calls)).toHaveLength(3));
    await screen.findByText(texts.noJobs);
    fireEvent.click(button(texts.previousDay));

    expect(await screen.findByText(job.jobName)).toBeTruthy();
    expect(dayInput().value).toBe("2026-02-28");
    fireEvent.click(button(texts.nextDay));
    await waitFor(() => expect(dayInput().value).toBe("2026-03-01"));
    await screen.findByText(texts.noJobs);
    expect(jobCalls(calls).map((call) => call.url)).toEqual([
      `${jobsUrl}?day=2026-12-24`,
      `${jobsUrl}?day=2026-12-23`,
      `${jobsUrl}?day=2026-03-01`,
      `${jobsUrl}?day=2026-02-28`,
      `${jobsUrl}?day=2026-03-01`,
    ]);
  });

  it("FDS-JOB-09.8, FDS-JOB-09.20, SDS-JOB-72, SDS-JOB-204, SDS-JOB-105 loads again only on Refresh", async () => {
    // Timers are faked too, so 10 minutes pass at once. They keep running, so Fluent's timing works.
    vi.useFakeTimers({
      toFake: ["Date", "setTimeout", "clearTimeout", "setInterval", "clearInterval"],
      shouldAdvanceTime: true,
    });
    vi.setSystemTime(new Date(2026, 11, 24, 10, 0, 0));
    const calls = stubRoutes({
      [`GET ${devicesUrl}`]: () => json(200, [device]),
      [jobsOf("2026-12-24")]: () => json(200, [job]),
    });
    renderAt("/");
    await screen.findByText(job.jobName);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(10 * 60 * 1000);
    });
    expect(calls).toHaveLength(3);

    fireEvent.click(button(texts.refresh));

    await waitFor(() => expect(calls).toHaveLength(6));
    expect(calls.map((call) => call.url).sort()).toEqual([
      devicesUrl,
      devicesUrl,
      queuesUrl,
      queuesUrl,
      `${jobsUrl}?day=2026-12-24`,
      `${jobsUrl}?day=2026-12-24`,
    ]);
  });

  it("FDS-JOB-09.10, SDS-JOB-74, SDS-JOB-105 shows No jobs instead of the table for an empty day", async () => {
    stubRoutes({
      [`GET ${devicesUrl}`]: () => json(200, [device]),
      [jobsOf("2026-12-24")]: () => json(200, []),
    });

    renderAt("/");

    expect(await screen.findByText(texts.noJobs)).toBeTruthy();
    expect(screen.queryByRole("grid")).toBeNull();
  });

  it("FDS-JOB-09.11, SDS-JOB-74, SDS-JOB-105 shows Loading… instead of the table while the jobs load", async () => {
    const answer = deferred<Response>();
    stubFetch((call) => (call.url === devicesUrl ? json(200, [device]) : answer.promise));

    renderAt("/");

    expect(await screen.findByText(texts.loading)).toBeTruthy();
    expect(screen.queryByRole("grid")).toBeNull();
    answer.resolve(json(200, [job]));
    expect(await screen.findByText(job.jobName)).toBeTruthy();
    expect(screen.queryByText(texts.loading)).toBeNull();
  });

  it("FDS-JOB-09.3, FDS-JOB-09.13, FDS-JOB-09.18, SDS-JOB-70, SDS-JOB-75, SDS-JOB-106, SDS-JOB-149, SDS-JOB-161 shows the columns with the start and the device name", async () => {
    stubRoutes({
      [`GET ${devicesUrl}`]: () => json(200, [device]),
      [jobsOf("2026-12-24")]: () => json(200, [job]),
    });
    renderAt("/");

    const row = (await screen.findByText(job.jobName)).closest('[role="row"]') as HTMLElement;
    const headers = screen.getAllByRole("columnheader").map((header) => header.textContent);
    expect(headers).toEqual([
      texts.jobStart,
      texts.jobItems.jobName,
      texts.jobItems.deviceId,
      texts.jobItems.nominalParts,
      `${texts.jobSendState} (${zone})`,
      texts.jobProgress,
      texts.actions,
    ]);
    const cells = within(row)
      .getAllByRole("gridcell")
      .map((cell) => cell.textContent);
    expect(cells.slice(0, 5)).toEqual([job.plannedStart, job.jobName, device.name, "1000", "Not sent"]);
  });

  it("FDS-JOB-09.19, SDS-JOB-70, SDS-JOB-161 keeps the table in answer order", async () => {
    const answer: JobDto[] = [
      { ...job, id: "b", jobName: "JOB-C", plannedStart: "06:00" },
      { ...job, id: "c", jobName: "JOB-A", plannedStart: "07:15" },
      { ...job, id: "a", jobName: "JOB-B", plannedStart: "07:15" },
    ];
    stubRoutes({
      [`GET ${devicesUrl}`]: () => json(200, [device]),
      [jobsOf("2026-12-24")]: () => json(200, answer),
    });
    renderAt("/");
    await screen.findByText("JOB-C");

    const rows = screen.getAllByRole("row").slice(1);
    const shown = rows.map((row) =>
      within(row)
        .getAllByRole("gridcell")
        .slice(0, 2)
        .map((cell) => cell.textContent),
    );
    expect(shown).toEqual([
      ["06:00", "JOB-C"],
      ["07:15", "JOB-A"],
      ["07:15", "JOB-B"],
    ]);
  });

  it("FDS-JOB-11.1, FDS-JOB-11.2, FDS-JOB-11.17, FDS-JOB-11.18, SDS-JOB-150, SDS-JOB-151, SDS-JOB-152, SDS-JOB-166, SDS-JOB-162 sends the shown day, shows Sending…, then reloads", async () => {
    const answer = deferred<Response>();
    const sent: JobDto = { ...job, sendState: 1, sentAt: "2026-12-24T09:00:00Z" };
    let done = false;
    const calls = stubFetch((call) => {
      if (call.url === devicesUrl) {
        return json(200, [device]);
      }
      if (call.method === "POST") {
        return answer.promise;
      }
      return json(200, call.url.endsWith("2026-12-25") ? [done ? sent : job] : []);
    });
    renderAt("/");
    await screen.findByText(texts.noJobs);
    fireEvent.click(button(texts.nextDay));
    await screen.findByText(job.jobName);

    fireEvent.click(button(texts.sendDay));

    const sending = await screen.findByRole("button", { name: texts.sending });
    expect(sending.hasAttribute("disabled")).toBe(true);
    expect(screen.queryByRole("button", { name: texts.sendDay })).toBeNull();
    done = true;
    answer.resolve(new Response(null, { status: 200 }));
    expect(await screen.findByText(`Sent: ${formatLocalTime(sent.sentAt!)}`)).toBeTruthy();
    expect(button(texts.sendDay).hasAttribute("disabled")).toBe(false);
    expect(calls.filter((call) => call.method === "POST")).toEqual([
      { method: "POST", url: `${jobsUrl}/send-day?day=2026-12-25`, body: undefined, contentType: null },
    ]);
    expect(jobCalls(calls).map((call) => call.url)).toEqual([
      `${jobsUrl}?day=2026-12-24`,
      `${jobsUrl}?day=2026-12-25`,
      `${jobsUrl}?day=2026-12-25`,
    ]);
  });

  it("FDS-JOB-09.14, SDS-JOB-75, SDS-JOB-106 shows the device id when no device has it", async () => {
    stubRoutes({
      [`GET ${devicesUrl}`]: () => json(200, []),
      [jobsOf("2026-12-24")]: () => json(200, [job]),
    });
    renderAt("/");

    expect(await screen.findByText(job.deviceId)).toBeTruthy();
  });

  it("FDS-JOB-09.15, FDS-JOB-09.16, SDS-JOB-78, SDS-JOB-79, SDS-JOB-106 shows Sent with the local time and the zone header", async () => {
    const sentAt = "2026-12-24T08:30:00Z";
    stubRoutes({
      [`GET ${devicesUrl}`]: () => json(200, [device]),
      [jobsOf("2026-12-24")]: () => json(200, [{ ...job, sendState: 1, sentAt }]),
    });
    renderAt("/");

    expect(await screen.findByText(`Sent: ${formatLocalTime(sentAt)}`)).toBeTruthy();
    expect(formatLocalTime(sentAt)).toBe(new Date(sentAt).toLocaleString());
    expect(screen.getByRole("columnheader", { name: `${texts.jobSendState} (${zone})` })).toBeTruthy();
  });

  it("FDS-JOB-09.17, SDS-JOB-68, SDS-JOB-80, SDS-JOB-106 shows Send failed with its reason", async () => {
    stubRoutes({
      [`GET ${devicesUrl}`]: () => json(200, [device]),
      [jobsOf("2026-12-24")]: () =>
        json(200, [{ ...job, sendState: 2, sendFailureReason: "The device did not answer." }]),
    });
    renderAt("/");

    expect(await screen.findByText("Send failed: The device did not answer.")).toBeTruthy();
  });

  it("FDS-JOB-10.16, SDS-JOB-76, SDS-JOB-106 shows the jobs unreachable banner instead of the table without a response", async () => {
    stubFetch((call) => (call.url === devicesUrl ? json(200, [device]) : Promise.reject(new TypeError("down"))));
    renderAt("/");

    expect(await screen.findByText(texts.jobServiceUnreachable)).toBeTruthy();
    expect(screen.queryByRole("grid")).toBeNull();
  });

  for (const status of [500, 502]) {
    it(`FDS-JOB-09.12, SDS-JOB-77, SDS-JOB-106 shows the request failed toast instead of the table on ${status}`, async () => {
      stubRoutes({
        [`GET ${devicesUrl}`]: () => json(200, [device]),
        [jobsOf("2026-12-24")]: () => json(status, {}),
      });
      renderAt("/");

      expect(await screen.findByText(texts.requestFailed)).toBeTruthy();
      expect(screen.queryByRole("grid")).toBeNull();
    });
  }

  it("FDS-JOB-10.8, FDS-JOB-10.9, FDS-JOB-10.10, SDS-JOB-90, SDS-JOB-108 deletes a job after confirmation and removes its row", async () => {
    let deleted = false;
    const calls = stubRoutes({
      [`GET ${devicesUrl}`]: () => json(200, [device]),
      [jobsOf("2026-12-24")]: () => json(200, deleted ? [] : [job]),
      [`DELETE ${jobsUrl}/${jobId}`]: () => {
        deleted = true;
        return new Response(null, { status: 204 });
      },
    });
    renderAt("/");
    await screen.findByText(job.jobName);

    fireEvent.click(button(texts.delete));
    const dialog = await screen.findByRole("dialog");
    expect(within(dialog).getByText(texts.deleteJobQuestion(job.jobName))).toBeTruthy();
    expect(calls.some((call) => call.method === "DELETE")).toBe(false);
    fireEvent.click(within(dialog).getByRole("button", { name: texts.delete }));

    expect(await screen.findByText(texts.noJobs)).toBeTruthy();
    expect(calls.filter((call) => call.method === "DELETE")).toHaveLength(1);
  });

  it("FDS-JOB-10.11, FDS-JOB-10.12, FDS-JOB-10.13, FDS-JOB-10.14, SDS-JOB-91, SDS-JOB-92, SDS-JOB-93, SDS-JOB-108 sends a job and shows Sending… then the returned state", async () => {
    const answer = deferred<Response>();
    const sentAt = "2026-12-24T09:00:00Z";
    const calls = stubFetch((call) => {
      if (call.url === devicesUrl) {
        return json(200, [device]);
      }
      if (call.url.startsWith(tagServiceUrl)) {
        return json(200, []);
      }
      return call.method === "POST" ? answer.promise : json(200, [job]);
    });
    renderAt("/");
    await screen.findByText(job.jobName);

    fireEvent.click(button(texts.send));

    expect(await screen.findByText(texts.sending)).toBeTruthy();
    expect(button(texts.send).hasAttribute("disabled")).toBe(true);
    answer.resolve(json(200, { ...job, sendState: 1, sentAt } satisfies JobDto));
    expect(await screen.findByText(`Sent: ${formatLocalTime(sentAt)}`)).toBeTruthy();
    expect(button(texts.send).hasAttribute("disabled")).toBe(false);
    expect(calls.filter((call) => call.method === "POST")).toMatchObject([{ url: `${jobsUrl}/${jobId}/send` }]);
    expect(jobCalls(calls)).toHaveLength(1);
  });

  it("FDS-JOB-07.6, SDS-JOB-94, SDS-JOB-108 reloads the table when the job to send does not exist", async () => {
    let gone = false;
    const calls = stubRoutes({
      [`GET ${devicesUrl}`]: () => json(200, [device]),
      [jobsOf("2026-12-24")]: () => json(200, gone ? [] : [job]),
      [`POST ${jobsUrl}/${jobId}/send`]: () => {
        gone = true;
        return json(404, {});
      },
    });
    renderAt("/");
    await screen.findByText(job.jobName);

    fireEvent.click(button(texts.send));

    expect(await screen.findByText(texts.noJobs)).toBeTruthy();
    expect(jobCalls(calls)).toHaveLength(2);
  });

  it("FDS-JOB-03.5, SDS-JOB-94, SDS-JOB-108 reloads the table when the job to edit does not exist", async () => {
    let gone = false;
    const calls = stubRoutes({
      [`GET ${devicesUrl}`]: () => json(200, [device]),
      [jobsOf("2026-12-24")]: () => json(200, gone ? [] : [job]),
      [`PUT ${jobsUrl}/${jobId}`]: () => {
        gone = true;
        return json(404, {});
      },
    });
    renderAt("/");
    await screen.findByText(job.jobName);

    fireEvent.click(button(texts.edit));
    const dialog = await screen.findByRole("dialog");
    act(() => (within(dialog).getByLabelText(texts.jobItems.jobName, { selector: "input" }) as HTMLInputElement).focus());
    fireEvent.click(within(dialog).getByRole("button", { name: texts.save }));

    expect(await screen.findByText(texts.noJobs)).toBeTruthy();
    expect(calls.filter((call) => call.method === "PUT")).toHaveLength(1);
    expect(jobCalls(calls)).toHaveLength(2);
  });

  it("FDS-JOB-04.3, SDS-JOB-94, SDS-JOB-108 reloads the table when the job to delete does not exist", async () => {
    let gone = false;
    const calls = stubRoutes({
      [`GET ${devicesUrl}`]: () => json(200, [device]),
      [jobsOf("2026-12-24")]: () => json(200, gone ? [] : [job]),
      [`DELETE ${jobsUrl}/${jobId}`]: () => {
        gone = true;
        return json(404, {});
      },
    });
    renderAt("/");
    await screen.findByText(job.jobName);

    fireEvent.click(button(texts.delete));
    const dialog = await screen.findByRole("dialog");
    fireEvent.click(within(dialog).getByRole("button", { name: texts.delete }));

    expect(await screen.findByText(texts.noJobs)).toBeTruthy();
    expect(calls.filter((call) => call.method === "DELETE")).toHaveLength(1);
    expect(jobCalls(calls)).toHaveLength(2);
  });

  it("FDS-JOB-10.16, SDS-JOB-76, SDS-JOB-108 shows the jobs unreachable banner instead of the table when a send gets no response", async () => {
    const calls = stubFetch((call) => {
      if (call.method === "POST") {
        return Promise.reject(new TypeError("down"));
      }
      return call.url === devicesUrl ? json(200, [device]) : json(200, [job]);
    });
    renderAt("/");
    await screen.findByText(job.jobName);

    fireEvent.click(button(texts.send));

    expect(await screen.findByText(texts.jobServiceUnreachable)).toBeTruthy();
    expect(screen.queryByRole("grid")).toBeNull();
    expect(calls.filter((call) => call.method === "POST")).toMatchObject([{ url: `${jobsUrl}/${jobId}/send` }]);
  });

  const imm = "http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#";
  const general = "http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/#";
  const jobTag = (id: string, path: string, interfaceName = "IMM_1", tagDevice = deviceId): TagDto => ({
    id,
    name: id,
    deviceId: tagDevice,
    address: `imm=${interfaceName}/${imm}Jobs/${path.split("/").map((name) => general + name).join("/")}`,
  });
  const progressTags = [
    jobTag("a-other-device", "ActiveJob/JobName", "IMM_1", "0193a2b4-0000-7000-8000-000000000009"),
    jobTag("b-name", "ActiveJob/JobName"),
    jobTag("c-second-interface", "ActiveJobValues/JobStatus", "IMM_2"),
    jobTag("d-status", "ActiveJobValues/JobStatus"),
    jobTag("e-good", "ActiveJobValues/JobGoodPartsCounter"),
    jobTag("f-bad", "ActiveJobValues/JobBadPartsCounter"),
  ];
  const tagValue = (tagId: string, value: unknown, quality = 0): TagValueDto => ({ tagId, value, quality, timestamp: "2026-12-24T09:00:00Z" });
  const sent: JobDto = { ...job, sendState: 1, sentAt: "2026-12-24T09:00:00Z" };
  const other: JobDto = { ...sent, id: "0193a2b4-0000-7000-8000-000000000004", jobName: "JOB-2" };
  const progressOf = (name: string) =>
    within(screen.getByText(name).closest('[role="row"]') as HTMLElement).getAllByRole("gridcell")[5].textContent;

  function stubProgress(jobs: JobDto[], onValues: () => Response | Promise<Response>, onTags = () => json(200, progressTags)) {
    return stubFetch((call) => {
      if (call.url === devicesUrl) {
        return json(200, [device]);
      }
      if (call.url === `${tagServiceUrl}/api/tags`) {
        return onTags();
      }
      return call.url.startsWith(`${tagServiceUrl}/api/tag-values?`) ? onValues() : json(200, jobs);
    });
  }

  it("FDS-JOB-13.1, FDS-JOB-13.2, FDS-JOB-13.3, FDS-JOB-13.4, SDS-JOB-176, SDS-JOB-177, SDS-JOB-178, SDS-JOB-181 shows the progress of the active job and refreshes it every 1 s", async () => {
    vi.useFakeTimers({ toFake: ["Date", "setInterval", "clearInterval"], shouldAdvanceTime: false });
    vi.setSystemTime(new Date(2026, 11, 24, 10, 0, 0));
    let values = [tagValue("b-name", job.jobName), tagValue("d-status", { value: 6, name: "X" }), tagValue("e-good", 120), tagValue("f-bad", 3)];
    const calls = stubProgress([sent, other], () => json(200, values));
    renderAt("/");

    await screen.findByText(job.jobName);
    await waitFor(() => expect(progressOf(job.jobName)).toBe("Job in production, 120 of 1000 good parts, 3 bad parts"));
    expect(progressOf(other.jobName)).toBe("");
    const valueCall = calls.find((call) => call.url.includes("/api/tag-values?"));
    expect(new URL(valueCall!.url).searchParams.getAll("tagId")).toEqual(["b-name", "d-status", "e-good", "f-bad"]);

    values = [tagValue("b-name", job.jobName), tagValue("d-status", 8), tagValue("e-good", 1000), tagValue("f-bad", 0, 1)];
    act(() => vi.advanceTimersByTime(1000));
    await waitFor(() => expect(progressOf(job.jobName)).toBe("Job finished, 1000 of 1000 good parts"));

    values = [tagValue("b-name", other.jobName), tagValue("d-status", 2)];
    act(() => vi.advanceTimersByTime(1000));
    await waitFor(() => expect(progressOf(other.jobName)).toBe("Set-up active"));
    expect(progressOf(job.jobName)).toBe("");
    expect(jobCalls(calls)).toHaveLength(1);
  });

  it("FDS-JOB-13.5, SDS-JOB-179, SDS-JOB-181 shows Progress not available for sent jobs while the TagService fails", async () => {
    stubProgress([sent, { ...other, sendState: 0, sentAt: null }], () => Promise.reject(new TypeError("Failed to fetch")));
    renderAt("/");

    expect(await screen.findByText(texts.progressNotAvailable)).toBeTruthy();
    expect(progressOf(job.jobName)).toBe(texts.progressNotAvailable);
    expect(progressOf(other.jobName)).toBe("");
    expect(screen.queryByText(texts.jobServiceUnreachable)).toBeNull();
  });

  it("FDS-JOB-13.1, SDS-JOB-176, SDS-JOB-181 asks the TagService nothing without a sent job", async () => {
    const calls = stubProgress([job], () => json(200, []));
    renderAt("/");

    await screen.findByText(job.jobName);
    expect(calls.filter((call) => call.url.startsWith(tagServiceUrl))).toEqual([]);
  });

  const queue: JobQueueDto = { deviceId, day: "2026-12-24", state: 1, reason: null, currentJobId: jobId, changedAt: "1" };
  const queueSwitch = () => screen.findByRole("switch", { name: texts.queueSwitch(device.name) }) as Promise<HTMLInputElement>;

  it("FDS-JOB-18.1, FDS-JOB-18.2, SDS-JOB-202, SDS-JOB-203, SDS-JOB-208 switches the job queue of a device of today on and shows its job", async () => {
    let queues: JobQueueDto[] = [];
    const calls = stubFetch(
      (call) => {
        if (call.method === "PUT") {
          queues = [queue];
          return json(200, queue);
        }
        return json(200, call.url === devicesUrl ? [device] : [job]);
      },
      () => queues,
    );
    renderAt("/");
    expect((await queueSwitch()).checked).toBe(false);

    fireEvent.click(await queueSwitch());

    expect(await screen.findByText(texts.queueRuns(job.jobName))).toBeTruthy();
    expect((await queueSwitch()).checked).toBe(true);
    expect(calls.filter((call) => call.method === "PUT")).toMatchObject([{ url: `${queuesUrl}/${deviceId}`, body: { enabled: true } }]);
    fireEvent.click(button(texts.nextDay));
    await waitFor(() => expect(screen.queryByRole("switch")).toBeNull());
  });

  it("FDS-JOB-18.2, FDS-JOB-18.3, SDS-JOB-202, SDS-JOB-208 shows why the queue waits and confirms the next job", async () => {
    let queues: JobQueueDto[] = [{ ...queue, state: 2, currentJobId: null, reason: "JOB-1 needs mould M-7" }];
    const calls = stubFetch(
      (call) => {
        if (call.method === "POST") {
          queues = [{ ...queue, currentJobId: null, changedAt: "2" }];
          return json(200, queues[0]);
        }
        return json(200, call.url === devicesUrl ? [device] : [job]);
      },
      () => queues,
    );
    renderAt("/");
    expect(await screen.findByText("JOB-1 needs mould M-7")).toBeTruthy();

    fireEvent.click(button(texts.startNextJob));

    expect(await screen.findByText(texts.queueWaitsForMachine)).toBeTruthy();
    expect(screen.queryByRole("button", { name: texts.startNextJob })).toBeNull();
    expect(calls.filter((call) => call.method === "POST")).toMatchObject([{ url: `${queuesUrl}/${deviceId}/confirm` }]);
  });

  it("FDS-JOB-09.20, FDS-JOB-18.2, FDS-JOB-18.4, FDS-JOB-18.5, SDS-JOB-203, SDS-JOB-204, SDS-JOB-205, SDS-JOB-208 follows the queue every 1 s and loads the table again on a change", async () => {
    vi.useFakeTimers({ toFake: ["Date", "setInterval", "clearInterval"], shouldAdvanceTime: false });
    vi.setSystemTime(new Date(2026, 11, 24, 10, 0, 0));
    let queues = [queue];
    let shown: JobDto = { ...job, runState: 1 };
    const calls = stubFetch(
      (call) => json(200, call.url === devicesUrl ? [device] : [shown]),
      () => queues,
    );
    const queueCalls = () => calls.filter((call) => call.url === queuesUrl).length;
    renderAt("/");
    await waitFor(() => expect(progressOf(job.jobName)).toBe(texts.runStarting));
    await waitFor(() => expect(queueCalls()).toBe(2));

    act(() => vi.advanceTimersByTime(1000));
    await waitFor(() => expect(queueCalls()).toBe(3));
    expect(jobCalls(calls)).toHaveLength(1);

    queues = [{ ...queue, state: 0, currentJobId: null, reason: "All jobs of the day are done", changedAt: "2" }];
    shown = { ...job, runState: 3 };
    act(() => vi.advanceTimersByTime(1000));
    expect(await screen.findByText("All jobs of the day are done")).toBeTruthy();
    await waitFor(() => expect(progressOf(job.jobName)).toBe(texts.runFinished));
    expect(jobCalls(calls)).toHaveLength(2);

    const before = queueCalls();
    act(() => vi.advanceTimersByTime(3000));
    expect(queueCalls()).toBe(before);
  });

  it("FDS-JOB-18.6, SDS-JOB-205, SDS-JOB-208 shows Stopped for a stopped job without progress", async () => {
    stubFetch((call) => json(200, call.url === devicesUrl ? [device] : [{ ...job, runState: 4 }]));
    renderAt("/");

    await screen.findByText(job.jobName);
    expect(progressOf(job.jobName)).toBe(texts.runStopped);
  });
});
