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
import type { LatestAlarmDto, LatestEventDto } from "../api/recordsApi";
import { alarmServiceUrl, eventServiceUrl, tagServiceUrl } from "../api/testData";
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
const eventsUrl = `${eventServiceUrl}/api/events/latest?deviceId=${press.id}&limit=10`;
const alarmsUrl = `${alarmServiceUrl}/api/alarms/latest?deviceId=${press.id}&limit=10`;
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
  onEvents = () => json(200, []),
  onAlarms = () => json(200, []),
}: {
  onDevices?: Handler;
  onDescription?: Handler;
  onTags?: Handler;
  onValues?: (ids: string[]) => Response | Promise<Response>;
  onAction?: (action: string) => Response | Promise<Response>;
  onEvents?: Handler;
  onAlarms?: Handler;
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
    if (call.method === "GET" && call.url === eventsUrl) {
      return onEvents();
    }
    if (call.method === "GET" && call.url === alarmsUrl) {
      return onAlarms();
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

/** Texts listed for the enumerations of the Status section. */
const statusItems = () =>
  within(screen.getByRole("region", { name: texts.faceplateSections.status })).queryAllByRole("listitem");
const options = () => statusItems().map((item) => item.textContent);
const highlighted = () =>
  statusItems()
    .filter((item) => item.getAttribute("aria-current") === "true")
    .map((item) => item.textContent);

const buttonLabels = [
  texts.faceplateActions.startJob,
  texts.faceplateActions.interruptJob,
  texts.faceplateActions.finishJob,
  texts.faceplateActions.stopAtCycleEnd,
  texts.faceplateActions.resetJobCounters,
  texts.faceplateActions.enableAutomaticRun,
  texts.faceplateActions.disableAutomaticRun,
  texts.faceplateActions.releaseProduction,
  texts.faceplateActions.withdrawProductionRelease,
  texts.faceplateActions.setMessage,
  texts.faceplateActions.clearMessage,
  texts.faceplateActions.setMachineTime,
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

  it("FDS-MLD-10.1, FDS-MLD-10.2, FDS-MLD-10.11, FDS-MLD-10.13, FDS-MLD-03.3, SDS-MLD-31, SDS-MLD-58, SDS-MLD-61 shows every variable of the first Interface in its section", async () => {
    stubTagService();

    open();

    await screen.findByRole("region", { name: texts.faceplateSections.status });
    const headings = screen.getAllByRole("heading", { level: 2 }).map((heading) => heading.textContent);
    expect(headings).toEqual([
      "Status",
      "Latest events",
      "Latest alarms",
      "Job counters",
      "Active job",
      "Identification",
      "Other data",
      "Other",
    ]);
    const labels = (title: string) => rows(title).map((row) => row[0]);
    expect(labels(texts.faceplateSections.status)).toEqual(["MachineMode"]);
    expect(labels(texts.faceplateSections.activeJob)).toEqual(["JobName", "StartTime"]);
    expect(labels(texts.faceplateSections.jobCounters)).toEqual([
      "JobCycleCounter",
      "CavityValues",
      "MouldId",
      "MachineModeCopy",
    ]);
    expect(labels(texts.faceplateSections.otherData)).toEqual(["MachineStatus/Stopped"]);
    expect(labels("Other")).toEqual(["MachineStatus/OtherComponent"]);
  });

  it("FDS-MLD-11.1, FDS-MLD-11.2, SDS-MLD-64, SDS-MLD-65, SDS-MLD-66, SDS-MLD-67, SDS-MLD-69 lists all enumeration values as text and highlights only the current one", async () => {
    let current: unknown = { value: 1, name: "AUTOMATIC" };
    stubTagService({ onValues: () => json(200, [value(mode.id, current)]) });

    open();

    await waitFor(() => expect(options()).toHaveLength(6));
    expect(options()).toEqual(["Other", "Automatic", "Semi-automatic", "Manual", "Setup", "Sleep"]);
    expect(highlighted()).toEqual(["Automatic"]);

    current = 3;
    tick(1000);
    await waitFor(() => expect(highlighted()).toEqual(["Manual"]));
  });

  it("FDS-MLD-11.3, SDS-MLD-65, SDS-MLD-69 shows an unknown number after the values and highlights none", async () => {
    stubTagService({ onValues: () => json(200, [value(mode.id, { value: 42, name: "X" })]) });

    open();

    await waitFor(() => expect(options()).toHaveLength(7));
    expect(options()[6]).toBe("42");
    expect(highlighted()).toEqual([]);
  });

  it("FDS-MLD-11.5, SDS-MLD-67, SDS-MLD-69 shows the missing or Bad value text in place of the values", async () => {
    let answer: TagValueDto[] = [value(mode.id, 1, 1)];
    stubTagService({ onValues: () => json(200, answer) });

    open();

    await waitFor(() => expect(rows(texts.faceplateSections.status)).toEqual([["MachineMode", texts.badQuality]]));
    answer = [];
    tick(1000);
    await waitFor(() => expect(rows(texts.faceplateSections.status)).toEqual([["MachineMode", texts.noValue]]));
    expect(options()).toEqual([]);
  });

  it("FDS-MLD-11.4, SDS-MLD-66, SDS-MLD-69 shows any other enumeration as its name or number", async () => {
    const variables = [
      variable("IMM_1", "MachineMESStatus/StandstillMessage/Classification", jobName.address, "Enumeration"),
      variable("IMM_1", "MachineMESStatus/StandstillMessage/Kind", mode.address, "Enumeration"),
    ];
    stubTagService({
      onDescription: () => json(200, { interfaces: [{ ...firstInterface, variables }] }),
      onValues: () => json(200, [value(jobName.id, { value: 3, name: null }), value(mode.id, { value: 1, name: "ERROR" })]),
    });

    open();

    await waitFor(() =>
      expect(rows(texts.faceplateSections.messages)).toEqual([
        ["StandstillMessage/Classification", "3"],
        ["StandstillMessage/Kind", "ERROR"],
      ]),
    );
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

    await waitFor(() =>
      expect(rows(texts.faceplateSections.otherData)).toEqual([["MachineStatus/Stopped", texts.badQuality]]),
    );
    expect(highlighted()).toEqual(["Semi-automatic"]);
    expect(rows(texts.faceplateSections.activeJob)).toEqual([
      ["JobName", "JOB-1"],
      ["StartTime", formatLocalTime(startedAt)],
    ]);
    expect(rows(texts.faceplateSections.jobCounters)).toEqual([
      ["JobCycleCounter", texts.noValue],
      ["CavityValues", '[{"cavity":1,"ok":true}]'],
      ["MouldId", texts.noTag],
      ["MachineModeCopy", "2"],
    ]);
    expect(screen.queryByText(formatLocalTime(timestamp))).toBeNull();
    const requested = new URL(valueCalls(calls)[0].url).searchParams.getAll("tagId");
    expect(requested).toEqual([mode.id, cycle.id, cavities.id, jobName.id, startTime.id, stopped.id]);
  });

  it("FDS-MLD-05.2, SDS-MLD-36, SDS-MLD-54 keeps the fields empty until the tags have answered ok", async () => {
    const tagsAnswer = deferred<Response>();
    stubTagService({ onTags: () => tagsAnswer.promise });

    open();

    await screen.findByRole("region", { name: texts.faceplateSections.jobCounters });
    expect(rows(texts.faceplateSections.jobCounters).map((row) => row[1])).toEqual(["", "", "", ""]);
    tagsAnswer.resolve(json(200, tags));
    await waitFor(() => expect(rows(texts.faceplateSections.jobCounters)[2]).toEqual(["MouldId", texts.noTag]));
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
    await waitFor(() => expect(highlighted()).toEqual(["Semi-automatic"]));
    expect(valueCalls(calls)).toHaveLength(1);

    current = 3;
    tick(999);
    expect(valueCalls(calls)).toHaveLength(1);
    tick(1);
    expect(valueCalls(calls)).toHaveLength(2);
    await waitFor(() => expect(highlighted()).toEqual(["Manual"]));

    await act(() => router.navigate("/moulding"));
    tick(3000);
    expect(valueCalls(calls)).toHaveLength(2);
  });

  it("FDS-MLD-07.1, FDS-MLD-07.7, FDS-MLD-12.1, FDS-MLD-13.1, SDS-MLD-24, SDS-MLD-40, SDS-MLD-41, SDS-MLD-55, SDS-MLD-85, SDS-MLD-86 shows the buttons and requests each action at once without confirmation", async () => {
    const calls = stubTagService();
    open();
    await screen.findByRole("button", { name: texts.faceplateActions.startJob });

    expect(screen.getAllByRole("button").map((shown) => shown.textContent)).toEqual(buttonLabels);
    const actions = [
      "StartJob",
      "InterruptJob",
      "FinishJob",
      "StopAtCycleEnd",
      "ResetJobCounters",
      "EnableAutomaticRun",
      "DisableAutomaticRun",
      "ReleaseProduction",
      "WithdrawProductionRelease",
      "ClearMESMessage",
      "SetMachineTime",
    ];
    const direct = buttonLabels.filter((label) => label !== texts.faceplateActions.setMessage);
    for (const [index, label] of direct.entries()) {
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
    await waitFor(() => expect(highlighted()).toEqual(["Semi-automatic"]));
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

  it("FDS-MLD-13.2, FDS-MLD-13.3, SDS-MLD-85, SDS-MLD-87, SDS-MLD-89 sends a message with text, severity, and id from its form", async () => {
    const calls = stubTagService();
    open();
    fireEvent.click(await screen.findByRole("button", { name: texts.faceplateActions.setMessage }));
    const dialog = await screen.findByRole("dialog");
    const send = within(dialog).getByRole("button", { name: texts.send }) as HTMLButtonElement;
    const enter = (label: string, value: string) =>
      fireEvent.change(within(dialog).getByLabelText((text) => text.replace("*", "").trim() === label), { target: { value } });

    expect(send.disabled).toBe(true);
    enter(texts.messageText, "Check mould");
    expect(send.disabled).toBe(false);
    for (const severity of ["0", "1001", "1.5", ""]) {
      enter(texts.messageSeverity, severity);
      expect(send.disabled).toBe(true);
    }
    enter(texts.messageSeverity, "700");
    enter(texts.messageId, "M-1");
    expect(actionCalls(calls)).toHaveLength(0);
    fireEvent.click(send);

    await screen.findByText(texts.actionAccepted(texts.faceplateActions.setMessage));
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(actionCalls(calls).map((call) => [call.url, call.body])).toEqual([
      [actionUrl("SetMESMessage"), { id: "M-1", message: "Check mould", severity: 700 }],
    ]);
  });

  it("FDS-MLD-13.2, SDS-MLD-87, SDS-MLD-89 sends no message when the form is cancelled", async () => {
    const calls = stubTagService();
    open();
    fireEvent.click(await screen.findByRole("button", { name: texts.faceplateActions.setMessage }));

    fireEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: texts.cancel }));

    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(actionCalls(calls)).toHaveLength(0);
  });

  const event = (n: number, message: string | null): LatestEventDto => ({
    deviceId: press.id,
    deviceTime: `2026-12-24T09:15:${String(n).padStart(2, "0")}Z`,
    severity: 100 + n,
    eventTypeName: "CycleParametersEventType",
    message,
    isAlarm: false,
    eventId: `evt-${n}`,
  });
  const alarm = (n: number, active: boolean): LatestAlarmDto => ({
    deviceId: press.id,
    conditionId: `cond-${n}`,
    active,
    severity: 700,
    message: `Alarm ${n}`,
    deviceTime: `2026-12-24T09:16:${String(n).padStart(2, "0")}Z`,
  });
  /** Cell texts of each record row of a list. */
  const records = (title: string) =>
    within(screen.getByRole("region", { name: title }))
      .queryAllByRole("row")
      .slice(1)
      .map((row) => within(row).getAllByRole("cell").map((cell) => cell.textContent));

  it("FDS-MLD-14.1, FDS-MLD-14.3, FDS-MLD-14.5, SDS-MLD-79, SDS-MLD-80, SDS-MLD-81, SDS-MLD-83, SDS-MLD-89 shows the latest events and refreshes them every 1 s", async () => {
    let events = [event(2, "Cycle finished"), event(1, null)];
    const calls = stubTagService({ onEvents: () => json(200, events) });
    const router = open();

    await waitFor(() =>
      expect(records(texts.latestEvents)).toEqual([
        [formatLocalTime(events[0].deviceTime), "102", "CycleParametersEventType", "Cycle finished"],
        [formatLocalTime(events[1].deviceTime), "101", "CycleParametersEventType", ""],
      ]),
    );
    expect(callsTo(calls, eventsUrl)).toHaveLength(1);
    events = [event(3, "Mould changed"), ...events];
    tick(1000);
    await waitFor(() => expect(records(texts.latestEvents)).toHaveLength(3));
    expect(records(texts.latestEvents)[0][3]).toBe("Mould changed");
    expect(callsTo(calls, eventsUrl)).toHaveLength(2);

    await act(() => router.navigate("/moulding"));
    tick(3000);
    expect(callsTo(calls, eventsUrl)).toHaveLength(2);
  });

  it("FDS-MLD-14.2, FDS-MLD-14.4, FDS-MLD-14.5, SDS-MLD-79, SDS-MLD-80, SDS-MLD-84, SDS-MLD-89 shows the latest alarms with their state and refreshes them every 1 s", async () => {
    let alarms = [alarm(2, true), alarm(1, false)];
    stubTagService({ onAlarms: () => json(200, alarms) });
    open();

    await waitFor(() =>
      expect(records(texts.latestAlarms)).toEqual([
        [formatLocalTime(alarms[0].deviceTime), "700", texts.alarmActive, "Alarm 2"],
        [formatLocalTime(alarms[1].deviceTime), "700", texts.alarmInactive, "Alarm 1"],
      ]),
    );
    alarms = [alarm(2, false), alarm(1, false)];
    tick(1000);
    await waitFor(() => expect(records(texts.latestAlarms)[0][2]).toBe(texts.alarmInactive));
  });

  it("FDS-MLD-14.6, FDS-MLD-14.7, SDS-MLD-82, SDS-MLD-89 shows empty lists and a failure only in its own list", async () => {
    let eventsAnswer: Handler = () => json(200, []);
    stubTagService({ onEvents: () => eventsAnswer(), onAlarms: () => json(500, {}) });
    open();

    await screen.findByText(texts.noEvents);
    await screen.findByText(texts.requestFailed);
    expect(within(screen.getByRole("region", { name: texts.latestAlarms })).getByText(texts.requestFailed)).toBeTruthy();
    eventsAnswer = unreachable;
    tick(1000);
    await screen.findByText(texts.eventServiceUnreachable);
    expect(screen.queryByText(texts.tagServiceUnreachable)).toBeNull();
    eventsAnswer = () => json(200, [event(1, "Back")]);
    tick(1000);
    await screen.findByText("Back");
    expect(screen.queryByText(texts.eventServiceUnreachable)).toBeNull();
  });
});
