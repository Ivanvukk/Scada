import { act, cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, stubRoutes, type FetchCall } from "@scada/ui-shared/fetchDouble";
import { device, job, jobId, jobServiceUrl } from "../api/testData";
import type { DeviceDto, JobDto, RecipeDto } from "../api/types";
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

const labels = texts.jobItems;
const jobsUrl = `${jobServiceUrl}/api/jobs`;
const otherDevice: DeviceDto = { id: "0193a2b4-0000-7000-8000-000000000009", name: "Press 2" };
const dialog = () => screen.getByRole("dialog");
const input = (label: string) => within(dialog()).getByLabelText(label, { selector: "input" }) as HTMLInputElement;
const type = (label: string, value: string) => fireEvent.change(input(label), { target: { value } });
const save = () => fireEvent.click(within(dialog()).getByRole("button", { name: texts.save }));
const deviceSelector = () => within(dialog()).getByRole("combobox", { name: labels.deviceId });
const textItems = [
  "jobName",
  "jobDescription",
  "customerName",
  "productionDatasetName",
  "productionDatasetDescription",
  "material",
  "productName",
  "productDescription",
  "mouldId",
] as const;
const numberItems = ["nominalParts", "nominalBoxParts", "expectedCycleTime", "numCavities"] as const;
const recipes: RecipeDto[] = [
  { name: "R-1", description: "Recipe 1" },
  { name: "R-2", description: "Recipe 2" },
];
const recipesUrl = (id: string) => `${jobServiceUrl}/api/devices/${id}/recipes`;
const recipeField = () => within(dialog()).getByRole("combobox", { name: labels.productionDatasetName });
const { id: _id, sendState: _state, sentAt: _sentAt, sendFailureReason: _reason, runState: _run, ...jobBody } = job;

/**
 * Opens the form with the named button and focuses its job name input. On a slow run, focus may not
 * reach the dialog by itself, and Fluent's focus trap then leaves the dialog aria-hidden.
 */
async function openForm(name: string) {
  fireEvent.click(screen.getByRole("button", { name }));
  const opened = await screen.findByRole("dialog");
  act(() => (within(opened).getByLabelText(labels.jobName, { selector: "input" }) as HTMLInputElement).focus());
  await waitFor(() => expect(screen.getByRole("dialog")).toBe(opened));
}

/** Stubs the device list, no recipes, the jobs of the given days, and the given extra routes. */
function stub(days: Record<string, JobDto[]>, extra: Record<string, (call: FetchCall) => Response> = {}) {
  const table: Record<string, (call: FetchCall) => Response> = {
    [`GET ${jobServiceUrl}/api/devices`]: () => json(200, [device, otherDevice]),
    [`GET ${recipesUrl(device.id)}`]: () => json(200, []),
    [`GET ${recipesUrl(otherDevice.id)}`]: () => json(200, []),
    ...extra,
  };
  for (const [day, jobs] of Object.entries(days)) {
    table[`GET ${jobsUrl}?day=${day}`] = () => json(200, jobs);
  }
  return stubRoutes(table);
}

describe("JobFormDialog", () => {
  it("FDS-JOB-10.1, FDS-JOB-10.2, FDS-JOB-01.13, SDS-JOB-82, SDS-JOB-83, SDS-JOB-107, SDS-JOB-162 New job opens an empty form with every item on the chosen day", async () => {
    stub({ "2026-12-24": [], "2026-12-25": [] });
    renderAt("/");
    await screen.findByText(texts.noJobs);
    fireEvent.click(screen.getByRole("button", { name: texts.nextDay }));
    await screen.findByText(texts.noJobs);

    await openForm(texts.jobNew);

    expect(within(dialog()).getByText(texts.jobNew)).toBeTruthy();
    expect(input(labels.plannedDay).type).toBe("date");
    expect(input(labels.plannedDay).value).toBe("2026-12-25");
    expect(input(labels.plannedStart).type).toBe("time");
    expect(input(labels.plannedStart).value).toBe("");
    for (const item of textItems) {
      expect(input(labels[item]).type, item).toBe("text");
      expect(input(labels[item]).value, item).toBe("");
    }
    for (const item of numberItems) {
      expect(input(labels[item]).type, item).toBe("number");
    }
    expect(within(dialog()).getByRole("switch", { name: labels.continueAtJobEnd })).toBeTruthy();
    expect(deviceSelector()).toBeTruthy();
  });

  it("FDS-JOB-10.3, FDS-JOB-10.4, FDS-JOB-01.13, SDS-JOB-83, SDS-JOB-84, SDS-JOB-85, SDS-JOB-87, SDS-JOB-107 saves a new job with the chosen device and shows its planned day", async () => {
    const created: JobDto = { ...job, deviceId: otherDevice.id, plannedDay: "2026-12-27" };
    const calls = stub(
      { "2026-12-24": [], "2026-12-27": [created] },
      { [`POST ${jobsUrl}`]: () => json(201, created) },
    );
    renderAt("/");
    await screen.findByText(texts.noJobs);
    await openForm(texts.jobNew);

    fireEvent.click(deviceSelector());
    const options = await screen.findAllByRole("option");
    expect(options.map((option) => option.textContent)).toEqual([device.name, otherDevice.name]);
    fireEvent.click(screen.getByRole("option", { name: otherDevice.name }));
    type(labels.plannedDay, "2026-12-27");
    type(labels.plannedStart, "06:30");
    type(labels.jobName, "JOB-1");
    type(labels.nominalParts, "1000");
    fireEvent.click(within(dialog()).getByRole("switch", { name: labels.continueAtJobEnd }));
    save();

    expect(await screen.findByText(created.jobName)).toBeTruthy();
    expect(screen.queryByRole("dialog")).toBeNull();
    expect((screen.getByLabelText(texts.jobDay, { selector: "input" }) as HTMLInputElement).value).toBe("2026-12-27");
    const post = calls.find((call) => call.method === "POST");
    expect(post?.body).toEqual({
      deviceId: otherDevice.id,
      plannedDay: "2026-12-27",
      plannedStart: "06:30",
      jobName: "JOB-1",
      jobDescription: "",
      customerName: "",
      productionDatasetName: "",
      productionDatasetDescription: "",
      material: "",
      productName: "",
      productDescription: "",
      continueAtJobEnd: true,
      nominalParts: 1000,
      nominalBoxParts: null,
      expectedCycleTime: null,
      mouldId: "",
      numCavities: null,
    });
  });

  it("FDS-JOB-10.6, FDS-JOB-10.7, SDS-JOB-89, SDS-JOB-85, SDS-JOB-107 Edit fills the form from the row and saves with PUT", async () => {
    const changed: JobDto = { ...job, jobName: "JOB-2" };
    let saved = false;
    const calls = stub(
      {},
      {
        [`GET ${jobsUrl}?day=2026-12-24`]: () => json(200, [saved ? changed : job]),
        [`PUT ${jobsUrl}/${jobId}`]: () => {
          saved = true;
          return json(200, changed);
        },
      },
    );
    renderAt("/");
    await screen.findByText(job.jobName);

    await openForm(texts.edit);
    expect(within(dialog()).getByText(texts.jobEdit)).toBeTruthy();
    expect(deviceSelector().textContent).toContain(device.name);
    expect(input(labels.plannedDay).value).toBe(job.plannedDay);
    expect(input(labels.plannedStart).value).toBe(job.plannedStart);
    for (const item of [...textItems, ...numberItems]) {
      expect(input(labels[item]).value, item).toBe(String(job[item]));
    }
    type(labels.jobName, "JOB-2");
    save();

    expect(await screen.findByText(changed.jobName)).toBeTruthy();
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(calls.find((call) => call.method === "PUT")?.body).toEqual({ ...jobBody, jobName: "JOB-2" });
  });

  it("FDS-JOB-10.5, SDS-JOB-88, SDS-JOB-107 choosing the job name shows every item and the send state", async () => {
    const failed: JobDto = { ...job, sendState: 2, sendFailureReason: "Rejected by the device." };
    const calls = stub({ "2026-12-24": [failed] });
    renderAt("/");

    fireEvent.click(await screen.findByText(job.jobName));

    const shown = await screen.findByRole("dialog");
    const terms = within(shown)
      .getAllByRole("term")
      .map((term) => term.textContent);
    expect(terms).toEqual([...Object.values(labels), texts.jobSendState]);
    const values = within(shown)
      .getAllByRole("definition")
      .map((value) => value.textContent);
    expect(values).toEqual([
      device.name,
      job.plannedDay,
      job.plannedStart,
      job.jobName,
      job.jobDescription,
      job.customerName,
      job.productionDatasetName,
      job.productionDatasetDescription,
      job.material,
      job.productName,
      job.productDescription,
      texts.no,
      "1000",
      "50",
      "12.5",
      job.mouldId,
      "4",
      "Send failed: Rejected by the device.",
    ]);
    expect(calls.filter((call) => call.url.startsWith(`${jobsUrl}/`))).toEqual([]);
  });

  it("FDS-JOB-10.15, SDS-JOB-86, SDS-JOB-107 a rejection shows the errors, keeps the values, and stays open", async () => {
    stub(
      { "2026-12-24": [] },
      {
        [`POST ${jobsUrl}`]: () =>
          json(422, { errors: { nominalParts: ["The value is required."], deviceId: ["The device is unknown."] } }),
      },
    );
    renderAt("/");
    await screen.findByText(texts.noJobs);
    await openForm(texts.jobNew);
    type(labels.jobName, "JOB-9");
    type(labels.material, "ABS");

    save();

    expect(await within(dialog()).findByText(`${labels.nominalParts}: The value is required.`)).toBeTruthy();
    expect(within(dialog()).getByText(`${labels.deviceId}: The device is unknown.`)).toBeTruthy();
    // The field message of FieldError, beside the summary line.
    await waitFor(() => expect(within(dialog()).getAllByText("The value is required.")).toHaveLength(1));
    expect(input(labels.jobName).value).toBe("JOB-9");
    expect(input(labels.material).value).toBe("ABS");
  });

  it("FDS-JOB-12.4, FDS-JOB-12.6, SDS-JOB-154, SDS-JOB-155, SDS-JOB-167, SDS-JOB-163 offers the recipes of the chosen device and fills name and description", async () => {
    const calls = stub({ "2026-12-24": [] }, { [`GET ${recipesUrl(otherDevice.id)}`]: () => json(200, recipes) });
    renderAt("/");
    await screen.findByText(texts.noJobs);
    await openForm(texts.jobNew);
    expect(calls.filter((call) => call.url.endsWith("/recipes"))).toEqual([]);

    fireEvent.click(deviceSelector());
    fireEvent.click(await screen.findByRole("option", { name: otherDevice.name }));
    await waitFor(() =>
      expect(calls.filter((call) => call.url.endsWith("/recipes")).map((call) => call.url)).toEqual([
        recipesUrl(otherDevice.id),
      ]),
    );
    fireEvent.click(recipeField());
    await waitFor(() =>
      expect(screen.getAllByRole("option").map((option) => option.textContent)).toEqual(["R-1", "R-2"]),
    );
    fireEvent.click(screen.getByRole("option", { name: "R-2" }));

    await waitFor(() => expect(input(labels.productionDatasetName).value).toBe("R-2"));
    expect(input(labels.productionDatasetDescription).value).toBe("Recipe 2");
    expect(within(dialog()).queryByText(texts.recipesNotAvailable)).toBeNull();
  });

  it("FDS-JOB-12.5, SDS-JOB-154, SDS-JOB-163 accepts free text as the production dataset name", async () => {
    const calls = stub({ "2026-12-24": [] }, { [`POST ${jobsUrl}`]: () => json(422, { errors: {} }) });
    renderAt("/");
    await screen.findByText(texts.noJobs);
    await openForm(texts.jobNew);
    fireEvent.click(deviceSelector());
    fireEvent.click(await screen.findByRole("option", { name: device.name }));

    type(labels.productionDatasetName, "DS-FREE");
    save();

    await waitFor(() => expect(calls.find((call) => call.method === "POST")).toBeTruthy());
    expect(calls.find((call) => call.method === "POST")?.body).toMatchObject({ productionDatasetName: "DS-FREE" });
    expect(input(labels.productionDatasetName).value).toBe("DS-FREE");
  });

  it("FDS-JOB-12.7, FDS-JOB-12.8, SDS-JOB-156, SDS-JOB-163 shows Recipes not available and keeps free text when the recipes cannot be read", async () => {
    stub({ "2026-12-24": [] }, { [`GET ${recipesUrl(device.id)}`]: () => new Response(null, { status: 502 }) });
    renderAt("/");
    await screen.findByText(texts.noJobs);
    await openForm(texts.jobNew);
    fireEvent.click(deviceSelector());
    fireEvent.click(await screen.findByRole("option", { name: device.name }));

    expect(await within(dialog()).findByText(texts.recipesNotAvailable)).toBeTruthy();
    type(labels.productionDatasetName, "DS-FREE");
    expect(input(labels.productionDatasetName).value).toBe("DS-FREE");
  });
});
