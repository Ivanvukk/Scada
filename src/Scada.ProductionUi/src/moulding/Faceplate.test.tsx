import { MessageBar, MessageBarBody } from "@fluentui/react-components";
import { act, cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { formatLocalTime } from "@scada/ui-shared";
import { json, stubFetch, type FetchCall } from "@scada/ui-shared/fetchDouble";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type {
  ActionResultDto,
  E77DeviceDto,
  MachineDescriptionContent,
  MachineInterface,
  MachineVariable,
} from "../api/mouldingApi";
import type { TagDto, TagValueDto } from "../api/tagsApi";
import { tagServiceUrl } from "../api/testData";
import { renderAt } from "../testRender";
import { texts } from "../texts";

beforeEach(() => {
  // Only the interval timer is faked, so the 1 s refresh runs on demand and Fluent's timing works.
  vi.useFakeTimers({ toFake: ["setInterval", "clearInterval"] });
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

const id = (n: number) => `0193a2b4-0000-7000-8000-${String(n).padStart(12, "0")}`;
const press: E77DeviceDto = { id: id(71), name: "Moulding 1" };
const otherPress: E77DeviceDto = { id: id(72), name: "Moulding 2" };
const devicesUrl = `${tagServiceUrl}/api/devices`;
const descriptionUrl = `${devicesUrl}/${press.id}/machine-description`;
const tagsUrl = `${tagServiceUrl}/api/tags`;
const valuesUrl = `${tagServiceUrl}/api/tag-values`;
const actionUrl = (action: string) => `${devicesUrl}/${press.id}/actions/${action}`;

const variable = (component: string, name: string, address: string, dataType: string): MachineVariable => ({
  component,
  name,
  address,
  dataType,
});

const firstInterface: MachineInterface = {
  name: "IMM_1",
  identification: { Manufacturer: "Acme", SerialNumber: "SN-1", Capabilities: ["a", "b"] },
  variables: [
    variable("IMM_1", "MachineStatus/MachineMode", "ns=2;s=MM", "Int32"),
    variable("IMM_1", "MachineStatus/Stopped", "ns=2;s=ST", "Boolean"),
    variable("IMM_1", "Jobs/ActiveJob/JobName", "ns=2;s=JN", "String"),
    variable("IMM_1", "Jobs/ActiveJob/StartTime", "ns=2;s=JS", "DateTime"),
    variable("IMM_1", "Jobs/ActiveJobValues/JobCycleCounter", "ns=2;s=CC", "UInt32"),
    variable("IMM_1", "Jobs/ActiveJobValues/CavityValues", "ns=2;s=CV", "Structure"),
    variable("IMM_1", "Jobs/ActiveJobValues/MouldId", "ns=2;s=MI", "String"),
    variable("IMM_1", "Jobs/ActiveJobValues/MachineModeCopy", "ns=2;s=MM", "Int32"),
    variable("Other", "MachineStatus/OtherComponent", "ns=2;s=OC", "String"),
  ],
};
const secondInterface: MachineInterface = {
  name: "IMM_2",
  identification: { Manufacturer: "Second" },
  variables: [variable("IMM_2", "MachineStatus/SecondMode", "ns=2;s=SM", "Int32")],
};
const content: MachineDescriptionContent = { interfaces: [firstInterface, secondInterface] };

const tag = (n: number, name: string, deviceId: string, address: string): TagDto => ({ id: id(n), name, deviceId, address });
// Ordered by name, as the TagService answers.
const otherDeviceJobName = tag(1, "Imm.Job", otherPress.id, "ns=2;s=JN");
const cavities = tag(2, "Imm.Cavities", press.id, "ns=2;s=CV");
const cycle = tag(3, "Imm.Cycle", press.id, "ns=2;s=CC");
const jobName = tag(4, "Imm.JobName", press.id, "ns=2;s=JN");
const mode = tag(5, "Imm.Mode", press.id, "ns=2;s=MM");
const secondMode = tag(6, "Imm.Mode2", press.id, "ns=2;s=MM");
const mouldIdOtherCase = tag(7, "Imm.MouldId", press.id, "ns=2;s=mi");
const startTime = tag(8, "Imm.StartTime", press.id, "ns=2;s=JS");
const stopped = tag(9, "Imm.Stopped", press.id, "ns=2;s=ST");
const tags = [otherDeviceJobName, cavities, cycle, jobName, mode, secondMode, mouldIdOtherCase, startTime, stopped];

const timestamp = "2026-12-24T09:15:30Z";
const startedAt = "2026-12-24T06:30:00Z";
const value = (tagId: string, current: unknown, quality = 0): TagValueDto => ({ tagId, value: current, quality, timestamp });
const values: TagValueDto[] = [
  value(otherDeviceJobName.id, "WRONG"),
  value(cavities.id, [{ cavity: 1, ok: true }]),
  value(jobName.id, "JOB-1"),
  value(mode.id, 2),
  value(secondMode.id, 99),
  value(startTime.id, startedAt),
  value(stopped.id, true, 1),
];

/** Values answer with the entries of the requested ids. */
const answerValues = (ids: string[]) => json(200, values.filter((entry) => ids.includes(entry.tagId)));
const accepted: ActionResultDto = { accepted: true, reason: null };

type Handler = () => Response | Promise<Response>;

/** TagService double by handler. */
function stubTagService({
  onDevices = () => json(200, [press, otherPress]),
  onDescription = () => json(200, content),
  onTags = () => json(200, tags),
  onValues = answerValues,
  onAction = () => json(200, accepted),
}: {
  onDevices?: Handler;
  onDescription?: Handler;
  onTags?: Handler;
  onValues?: (ids: string[]) => Response | Promise<Response>;
  onAction?: (action: string) => Response | Promise<Response>;
} = {}): FetchCall[] {
  return stubFetch((call) => {
    if (call.method === "GET" && call.url === devicesUrl) {
      return onDevices();
    }
    if (call.method === "GET" && call.url === descriptionUrl) {
      return onDescription();
    }
    if (call.method === "GET" && call.url === tagsUrl) {
      return onTags();
    }
    if (call.method === "GET" && call.url.startsWith(`${valuesUrl}?`)) {
      return onValues(new URL(call.url).searchParams.getAll("tagId"));
    }
    if (call.method === "POST" && call.url.startsWith(`${devicesUrl}/${press.id}/actions/`)) {
      return onAction(call.url.slice(call.url.lastIndexOf("/") + 1));
    }
    return new Response(`no test response for ${call.method} ${call.url}`, { status: 599 });
  });
}

const unreachable = () => Promise.reject(new TypeError("Failed to fetch"));
const tick = (ms: number) => act(() => vi.advanceTimersByTime(ms));
const callsTo = (calls: FetchCall[], url: string) => calls.filter((call) => call.url === url);
const valueCalls = (calls: FetchCall[]) => calls.filter((call) => call.url.startsWith(`${valuesUrl}?`));
const actionCalls = (calls: FetchCall[]) => calls.filter((call) => call.method === "POST");
const open = () => renderAt(`/moulding/${press.id}`);

/** Name and value of each row of the section with the given heading. */
const rows = (title: string) => {
  const section = screen.getByRole("region", { name: title });
  const names = within(section).queryAllByRole("term");
  const shown = within(section).queryAllByRole("definition");
  return names.map((name, index) => [name.textContent, shown[index].textContent]);
};

const buttonLabels = [
  texts.faceplateActions.startJob,
  texts.faceplateActions.interruptJob,
  texts.faceplateActions.finishJob,
  texts.faceplateActions.stopAtCycleEnd,
  texts.faceplateActions.resetJobCounters,
];
const button = (name: string) => screen.getByRole("button", { name }) as HTMLButtonElement;

/** Icon markup of a MessageBar, which differs by intent. */
const iconOf = (bar: Element | null) => bar?.querySelector(".fui-MessageBar__icon")?.innerHTML;

/** Icon markup of a MessageBar with the given intent. */
function intentIcon(intent: "success" | "error") {
  const shown = render(
    <MessageBar intent={intent}>
      <MessageBarBody>x</MessageBarBody>
    </MessageBar>,
  );
  const icon = iconOf(shown.container.querySelector(".fui-MessageBar"));
  shown.unmount();
  return icon;
}

/** A promise that the test resolves by hand. */
function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((done) => {
    resolve = done;
  });
  return { promise, resolve };
}

describe("Faceplate", () => {
  it("FDS-MLD-01.4, FDS-MLD-03.1, FDS-MLD-03.3, SDS-MLD-31, SDS-MLD-32, SDS-MLD-53, SDS-MLD-56 shows the device name as title and the identification of the first Interface", async () => {
    stubTagService();

    open();

    expect(await screen.findByRole("heading", { level: 1, name: press.name })).toBeTruthy();
    await waitFor(() =>
      expect(rows(texts.faceplateSections.identification)).toEqual([
        ["Manufacturer", "Acme"],
        ["SerialNumber", "SN-1"],
        ["Capabilities", '["a","b"]'],
      ]),
    );
    expect(screen.queryByText("Second")).toBeNull();
    expect(screen.queryByText("SecondMode")).toBeNull();
  });

  it("FDS-MLD-04.1, FDS-MLD-04.2, FDS-MLD-04.3, FDS-MLD-03.3, SDS-MLD-31, SDS-MLD-33, SDS-MLD-34, SDS-MLD-53 shows the sections with the variables of the Interface by name", async () => {
    stubTagService();

    open();

    await screen.findByRole("region", { name: texts.faceplateSections.machineStatus });
    const labels = (title: string) => rows(title).map((row) => row[0]);
    expect(labels(texts.faceplateSections.machineStatus)).toEqual(["MachineMode", "Stopped"]);
    expect(labels(texts.faceplateSections.activeJob)).toEqual(["JobName", "StartTime"]);
    expect(labels(texts.faceplateSections.activeJobValues)).toEqual([
      "JobCycleCounter",
      "CavityValues",
      "MouldId",
      "MachineModeCopy",
    ]);
    expect(screen.queryByText("OtherComponent")).toBeNull();
  });

  it("FDS-MLD-03.2, SDS-MLD-30, SDS-MLD-53 shows No Machine description and no buttons for a device without one", async () => {
    stubTagService({ onDescription: () => json(404, {}) });

    open();

    await screen.findByText(texts.noMachineDescription);
    expect(screen.queryAllByRole("button")).toEqual([]);
  });

  it("FDS-MLD-03.4, SDS-MLD-30, SDS-MLD-53 shows No Machine description and no buttons for a Machine description without Interface", async () => {
    stubTagService({ onDescription: () => json(200, { interfaces: [] }) });

    open();

    await screen.findByText(texts.noMachineDescription);
    expect(screen.queryAllByRole("button")).toEqual([]);
    cleanup();

    stubTagService({ onDescription: () => json(200, {}) });
    open();

    await screen.findByText(texts.noMachineDescription);
    expect(screen.queryAllByRole("button")).toEqual([]);
  });

  it("FDS-MLD-06.2, SDS-MLD-29, SDS-MLD-53 loads the Machine description and the tags once per opening", async () => {
    const calls = stubTagService();
    const router = open();
    await waitFor(() => expect(valueCalls(calls)).toHaveLength(1));

    tick(3000);

    expect(callsTo(calls, descriptionUrl)).toHaveLength(1);
    expect(callsTo(calls, tagsUrl)).toHaveLength(1);
    expect(callsTo(calls, devicesUrl)).toHaveLength(1);
    await act(() => router.navigate("/moulding"));
    await act(() => router.navigate(`/moulding/${press.id}`));
    await waitFor(() => expect(callsTo(calls, descriptionUrl)).toHaveLength(2));
    expect(callsTo(calls, tagsUrl)).toHaveLength(2);
  });

  it("FDS-MLD-05.1, FDS-MLD-05.2, FDS-MLD-05.3, FDS-MLD-05.4, FDS-MLD-05.5, FDS-MLD-05.7, FDS-MLD-05.8, FDS-MLD-05.9, SDS-MLD-09, SDS-MLD-35, SDS-MLD-36, SDS-MLD-37, SDS-MLD-54 shows each field value of its field tag", async () => {
    const calls = stubTagService();

    open();

    await waitFor(() => expect(rows(texts.faceplateSections.machineStatus)).toEqual([
      ["MachineMode", "2"],
      ["Stopped", texts.badQuality],
    ]));
    expect(rows(texts.faceplateSections.activeJob)).toEqual([
      ["JobName", "JOB-1"],
      ["StartTime", formatLocalTime(startedAt)],
    ]);
    expect(rows(texts.faceplateSections.activeJobValues)).toEqual([
      ["JobCycleCounter", texts.noValue],
      ["CavityValues", '[{"cavity":1,"ok":true}]'],
      ["MouldId", texts.noTag],
      ["MachineModeCopy", "2"],
    ]);
    expect(screen.queryByText(formatLocalTime(timestamp))).toBeNull();
    const requested = new URL(valueCalls(calls)[0].url).searchParams.getAll("tagId");
    expect(requested).toEqual([mode.id, stopped.id, jobName.id, startTime.id, cycle.id, cavities.id]);
  });

  it("FDS-MLD-05.2, SDS-MLD-36, SDS-MLD-54 keeps the fields empty until the tags have answered ok", async () => {
    const tagsAnswer = deferred<Response>();
    stubTagService({ onTags: () => tagsAnswer.promise });

    open();

    await screen.findByRole("region", { name: texts.faceplateSections.activeJobValues });
    expect(rows(texts.faceplateSections.activeJobValues).map((row) => row[1])).toEqual(["", "", "", ""]);
    tagsAnswer.resolve(json(200, tags));
    await waitFor(() => expect(rows(texts.faceplateSections.activeJobValues)[2]).toEqual(["MouldId", texts.noTag]));
  });

  it("FDS-MLD-05.6, SDS-MLD-38, SDS-MLD-54 shows a DateTime value in local time", async () => {
    stubTagService();

    open();

    await waitFor(() =>
      expect(rows(texts.faceplateSections.activeJob)[1]).toEqual(["StartTime", new Date(startedAt).toLocaleString()]),
    );
  });

  it("FDS-MLD-06.1, SDS-MLD-39, SDS-MLD-54 refreshes the field values every 1 s while the faceplate is shown", async () => {
    let current = 2;
    const calls = stubTagService({
      onValues: (ids) => json(200, ids.includes(mode.id) ? [value(mode.id, current)] : []),
    });
    const router = open();
    await waitFor(() => expect(rows(texts.faceplateSections.machineStatus)[0]).toEqual(["MachineMode", "2"]));
    expect(valueCalls(calls)).toHaveLength(1);

    current = 3;
    tick(999);
    expect(valueCalls(calls)).toHaveLength(1);
    tick(1);
    expect(valueCalls(calls)).toHaveLength(2);
    await waitFor(() => expect(rows(texts.faceplateSections.machineStatus)[0]).toEqual(["MachineMode", "3"]));

    await act(() => router.navigate("/moulding"));
    tick(3000);
    expect(valueCalls(calls)).toHaveLength(2);
  });

  it("FDS-MLD-07.1, FDS-MLD-07.7, SDS-MLD-24, SDS-MLD-40, SDS-MLD-41, SDS-MLD-55 shows the buttons and requests each action at once without confirmation", async () => {
    const calls = stubTagService();
    open();
    await screen.findByRole("button", { name: texts.faceplateActions.startJob });

    expect(screen.getAllByRole("button").map((shown) => shown.textContent)).toEqual(buttonLabels);
    const actions = ["StartJob", "InterruptJob", "FinishJob", "StopAtCycleEnd", "ResetJobCounters"];
    for (const [index, label] of buttonLabels.entries()) {
      fireEvent.click(button(label));
      expect(actionCalls(calls).map((call) => call.url)).toEqual(actions.slice(0, index + 1).map(actionUrl));
      expect(screen.queryByRole("dialog")).toBeNull();
      expect(screen.queryByRole("alertdialog")).toBeNull();
      await screen.findByText(texts.actionAccepted(label));
    }
  });

  it("FDS-MLD-07.10, SDS-MLD-42, SDS-MLD-55 disables a button while its action runs until the result shows", async () => {
    const answer = deferred<Response>();
    stubTagService({ onAction: () => answer.promise });
    open();
    await screen.findByRole("button", { name: texts.faceplateActions.finishJob });

    fireEvent.click(button(texts.faceplateActions.finishJob));

    await waitFor(() => expect(button(texts.faceplateActions.finishJob).disabled).toBe(true));
    expect(button(texts.faceplateActions.startJob).disabled).toBe(false);
    answer.resolve(json(200, accepted));
    await screen.findByText(texts.actionAccepted(texts.faceplateActions.finishJob));
    expect(button(texts.faceplateActions.finishJob).disabled).toBe(false);
  });

  it("FDS-MLD-08.1, FDS-MLD-08.2, FDS-MLD-08.3, FDS-MLD-08.4, FDS-MLD-08.6, FDS-MLD-08.7, SDS-MLD-43, SDS-MLD-57, SDS-MLD-55 shows each action result naming the action", async () => {
    const answers: Record<string, ActionResultDto> = {
      StartJob: accepted,
      InterruptJob: { accepted: false, reason: "Bad status 0x80340000" },
      FinishJob: { accepted: false, reason: "Rejected: NotConnected" },
      StopAtCycleEnd: { accepted: false, reason: "no reply in time" },
      ResetJobCounters: { accepted: false, reason: "Outcome unknown" },
    };
    stubTagService({ onAction: (action) => json(200, answers[action]) });
    open();
    await screen.findByRole("button", { name: texts.faceplateActions.startJob });

    const expected = [
      [texts.faceplateActions.startJob, "Start job accepted"],
      [texts.faceplateActions.interruptJob, "Interrupt job failed: Bad status 0x80340000"],
      [texts.faceplateActions.finishJob, "Finish job failed: Rejected: NotConnected"],
      [texts.faceplateActions.stopAtCycleEnd, "Stop at cycle end failed: no reply in time"],
      [texts.faceplateActions.resetJobCounters, "Reset job counters failed: Outcome unknown"],
    ];
    expect(intentIcon("success")).toBeTruthy();
    expect(intentIcon("success")).not.toBe(intentIcon("error"));
    for (const [label, text] of expected) {
      fireEvent.click(button(label));
      const shown = await screen.findByText(text);
      const intent = text.endsWith("accepted") ? "success" : "error";
      expect(iconOf(shown.closest(".fui-MessageBar"))).toBe(intentIcon(intent));
    }
  });

  it("FDS-MLD-08.5, SDS-MLD-44, SDS-MLD-55 keeps an action result until the next action or leaving the faceplate", async () => {
    const answer = deferred<Response>();
    let next: () => Response | Promise<Response> = () => json(200, accepted);
    stubTagService({ onAction: () => next() });
    const router = open();
    await screen.findByRole("button", { name: texts.faceplateActions.startJob });

    fireEvent.click(button(texts.faceplateActions.startJob));
    await screen.findByText(texts.actionAccepted(texts.faceplateActions.startJob));
    tick(5000);
    expect(screen.getByText(texts.actionAccepted(texts.faceplateActions.startJob))).toBeTruthy();

    next = () => answer.promise;
    fireEvent.click(button(texts.faceplateActions.finishJob));
    await waitFor(() => expect(screen.queryByText(texts.actionAccepted(texts.faceplateActions.startJob))).toBeNull());
    answer.resolve(json(200, accepted));
    await screen.findByText(texts.actionAccepted(texts.faceplateActions.finishJob));

    await act(() => router.navigate("/moulding"));
    await act(() => router.navigate(`/moulding/${press.id}`));
    await screen.findByRole("button", { name: texts.faceplateActions.startJob });
    expect(screen.queryByText(texts.actionAccepted(texts.faceplateActions.finishJob))).toBeNull();
  });

  it("FDS-MLD-09.1, FDS-MLD-09.3, SDS-MLD-46, SDS-MLD-47, SDS-MLD-55 shows one unreachable message while the polls fail until an ok answer", async () => {
    let reachable = true;
    const calls = stubTagService({ onValues: (ids) => (reachable ? answerValues(ids) : unreachable()) });
    open();
    await waitFor(() => expect(rows(texts.faceplateSections.machineStatus)[0]).toEqual(["MachineMode", "2"]));
    reachable = false;

    for (let poll = 0; poll < 3; poll++) {
      tick(1000);
    }

    await screen.findByText(texts.tagServiceUnreachable);
    await waitFor(() => expect(valueCalls(calls)).toHaveLength(4));
    await act(() => new Promise((done) => setTimeout(done, 50)));
    expect(screen.getAllByText(texts.tagServiceUnreachable)).toHaveLength(1);
    reachable = true;
    tick(1000);
    await waitFor(() => expect(screen.queryByText(texts.tagServiceUnreachable)).toBeNull());
  });

  it("FDS-MLD-09.2, FDS-MLD-09.3, SDS-MLD-46, SDS-MLD-47, SDS-MLD-55 shows one request failed message for failed loads and polls", async () => {
    stubTagService({ onTags: () => json(500, {}), onDescription: () => json(500, {}) });

    open();

    await screen.findByText(texts.requestFailed);
    await act(() => new Promise((done) => setTimeout(done, 50)));
    expect(screen.getAllByText(texts.requestFailed)).toHaveLength(1);
  });

  it("FDS-MLD-09.1, FDS-MLD-09.2, FDS-MLD-09.3, SDS-MLD-48, SDS-MLD-55 shows a failed action request only while no other failure message shows", async () => {
    let actionAnswer: () => Response | Promise<Response> = unreachable;
    let pollsFail = false;
    stubTagService({
      onAction: () => actionAnswer(),
      onValues: (ids) => (pollsFail ? json(500, {}) : answerValues(ids)),
    });
    open();
    await screen.findByRole("button", { name: texts.faceplateActions.startJob });

    fireEvent.click(button(texts.faceplateActions.startJob));
    await screen.findByText(texts.tagServiceUnreachable);

    actionAnswer = () => json(500, {});
    fireEvent.click(button(texts.faceplateActions.startJob));
    await screen.findByText(texts.requestFailed);
    expect(screen.queryByText(texts.tagServiceUnreachable)).toBeNull();

    pollsFail = true;
    tick(1000);
    fireEvent.click(button(texts.faceplateActions.startJob));
    await waitFor(() => expect(button(texts.faceplateActions.startJob).disabled).toBe(false));
    await act(() => new Promise((done) => setTimeout(done, 50)));
    expect(screen.getAllByText(texts.requestFailed)).toHaveLength(1);
  });
});
