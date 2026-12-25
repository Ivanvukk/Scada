import { act, cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { formatLocalTime } from "@scada/ui-shared";
import { json, stubFetch, type FetchCall } from "@scada/ui-shared/fetchDouble";
import type { TagDto, TagValueDto } from "../api/tagsApi";
import { jobServiceUrl, tagServiceUrl } from "../api/testData";
import { renderAt } from "../testRender";
import { texts } from "../texts";

beforeEach(() => {
  // Only the interval timer is faked, so the 1 s refresh runs on demand and Fluent's timing works.
  vi.useFakeTimers({ toFake: ["setInterval", "clearInterval"] });
  localStorage.clear();
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  vi.unstubAllGlobals();
  localStorage.clear();
});

const storageKey = "scada.tagWatch";
const tagsUrl = `${tagServiceUrl}/api/tags`;
const valuesUrl = `${tagServiceUrl}/api/tag-values`;

const tagId = (n: number) => `0193a2b4-0000-7000-8000-${String(n).padStart(12, "0")}`;
const tag = (n: number, name: string): TagDto => ({ id: tagId(n), name, deviceId: tagId(100), address: `ns=2;i=${n}` });
const temperature = tag(1, "Line1.Temperature");
const pressure = tag(2, "Line1.Pressure");
const speeds = tag(3, "Line2.Speeds");
const recipe = tag(4, "Line2.Recipe");
const idle = tag(5, "Line2.Idle");
const deletedId = tagId(9);
const tags = [temperature, pressure, speeds, recipe, idle];

const timestamp = "2026-12-24T09:15:30Z";
const values: TagValueDto[] = [
  { tagId: temperature.id, value: 21.5, quality: 0, timestamp },
  { tagId: pressure.id, value: 3.2, quality: 1, timestamp },
  { tagId: speeds.id, value: [1, 2, 3], quality: 0, timestamp },
  { tagId: recipe.id, value: { name: "R-1", step: 2 }, quality: 0, timestamp },
];

/** Values answer with the entries of the requested ids. */
const answerValues = (ids: string[]) => json(200, values.filter((entry) => ids.includes(entry.tagId)));

/** TagService double: tags and values by handler, JobService answers empty lists. */
function stubTagService(
  onTags: () => Response | Promise<Response> = () => json(200, tags),
  onValues: (ids: string[]) => Response | Promise<Response> = answerValues,
): FetchCall[] {
  return stubFetch((call) => {
    if (call.url === tagsUrl) {
      return onTags();
    }
    if (call.url.startsWith(`${valuesUrl}?`)) {
      return onValues(new URL(call.url).searchParams.getAll("tagId"));
    }
    if (call.url.startsWith(jobServiceUrl)) {
      return json(200, []);
    }
    return new Response(`no test response for ${call.method} ${call.url}`, { status: 599 });
  });
}

const unreachable = () => Promise.reject(new TypeError("Failed to fetch"));
const watch = (...ids: string[]) => localStorage.setItem(storageKey, JSON.stringify(ids));
const stored = () => JSON.parse(localStorage.getItem(storageKey) ?? "null") as unknown;
const valueCalls = (calls: FetchCall[]) => calls.filter((call) => call.url.startsWith(`${valuesUrl}?`));
const bodyRows = () => screen.getAllByRole("row").slice(1);
const cellTexts = () => bodyRows().map((row) => within(row).getAllByRole("gridcell").map((cell) => cell.textContent));
const picker = () => screen.getByRole("combobox", { name: texts.addTag }) as HTMLInputElement;
const optionTexts = () => screen.getAllByRole("option").map((option) => option.textContent);
const tick = (ms: number) => act(() => vi.advanceTimersByTime(ms));

/** Opens the picker and selects the tag with the given name. */
async function choose(name: string) {
  fireEvent.click(picker());
  fireEvent.click(await screen.findByRole("option", { name }));
}

/** A promise that the test resolves by hand. */
function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((done) => {
    resolve = done;
  });
  return { promise, resolve };
}

describe("TagWatchView", () => {
  it("FDS-TWT-03.1, FDS-TWT-03.2, SDS-TWT-27, SDS-TWT-43 shows one row per watched tag in watch list order with the columns", async () => {
    watch(pressure.id, temperature.id);
    stubTagService();

    renderAt("/tag-watch");

    await waitFor(() => expect(cellTexts().map((cells) => cells[0])).toEqual([pressure.name, temperature.name]));
    expect(screen.getAllByRole("columnheader").map((header) => header.textContent)).toEqual([
      texts.tagName,
      texts.currentValue,
      texts.lastUpdate,
      texts.actions,
    ]);
  });

  it("FDS-TWT-03.3, FDS-TWT-03.4, FDS-TWT-03.5, FDS-TWT-03.7, SDS-TWT-28, SDS-TWT-29, SDS-TWT-30, SDS-TWT-32, SDS-TWT-43 shows the cell texts", async () => {
    watch(temperature.id, pressure.id, speeds.id, recipe.id, idle.id, deletedId);
    stubTagService();

    renderAt("/tag-watch");

    const time = formatLocalTime(timestamp);
    await waitFor(() =>
      expect(cellTexts()).toEqual([
        [temperature.name, "21.5", time, texts.remove],
        [pressure.name, texts.badQuality, time, texts.remove],
        [speeds.name, "[1,2,3]", time, texts.remove],
        [recipe.name, '{"name":"R-1","step":2}', time, texts.remove],
        [idle.name, texts.noValue, "", texts.remove],
        [texts.tagNotFound, texts.noValue, "", texts.remove],
      ]),
    );
  });

  it("FDS-TWT-03.6, FDS-TWT-03.8, SDS-TWT-33, SDS-TWT-43 shows the timestamp of the value in local time", async () => {
    watch(temperature.id);
    stubTagService();

    renderAt("/tag-watch");

    await waitFor(() => expect(cellTexts()[0][2]).toBe(new Date(timestamp).toLocaleString()));
  });

  it("FDS-TWT-03.4, FDS-TWT-03.5, SDS-TWT-28, SDS-TWT-31, SDS-TWT-43 keeps name and value cells empty until the answers are ok", async () => {
    watch(temperature.id);
    const tagsAnswer = deferred<Response>();
    const valuesAnswer = deferred<Response>();
    stubTagService(
      () => tagsAnswer.promise,
      () => valuesAnswer.promise,
    );

    renderAt("/tag-watch");

    await waitFor(() => expect(cellTexts()).toEqual([["", "", "", texts.remove]]));
    tagsAnswer.resolve(json(500, {}));
    await screen.findByText(texts.requestFailed);
    expect(cellTexts()).toEqual([["", "", "", texts.remove]]);
    valuesAnswer.resolve(answerValues([temperature.id]));
    await waitFor(() => expect(cellTexts()).toEqual([["", "21.5", formatLocalTime(timestamp), texts.remove]]));
  });

  it("FDS-TWT-03.9, SDS-TWT-34, SDS-TWT-37, SDS-TWT-43 shows the empty list text and sends no values request", async () => {
    const calls = stubTagService();

    renderAt("/tag-watch");

    await screen.findByText(texts.noWatchedTags);
    expect(screen.queryByRole("grid")).toBeNull();
    tick(3000);
    expect(valueCalls(calls)).toEqual([]);
  });

  it("FDS-TWT-04.1, FDS-TWT-04.2, FDS-TWT-04.4, FDS-TWT-04.7, SDS-TWT-22, SDS-TWT-24, SDS-TWT-25, SDS-TWT-44 adds a chosen configured tag and stores the list in the browser", async () => {
    const calls = stubTagService();
    renderAt("/tag-watch");
    await screen.findByText(texts.noWatchedTags);

    fireEvent.click(picker());
    await waitFor(() => expect(optionTexts()).toEqual(tags.map((tag) => tag.name)));
    fireEvent.click(screen.getByRole("option", { name: pressure.name }));
    await choose(temperature.name);

    await waitFor(() => expect(cellTexts().map((cells) => cells[0])).toEqual([pressure.name, temperature.name]));
    expect(stored()).toEqual([pressure.id, temperature.id]);
    tick(1000);
    expect(calls.filter((call) => call.url === tagsUrl)).toHaveLength(1);
    expect(calls.every((call) => call.url.startsWith(tagServiceUrl))).toBe(true);
  });

  it("FDS-TWT-04.6, SDS-TWT-25, SDS-TWT-44 leaves the watch list unchanged when a watched tag is chosen again", async () => {
    watch(temperature.id);
    stubTagService();
    renderAt("/tag-watch");
    await waitFor(() => expect(cellTexts()[0][0]).toBe(temperature.name));

    await choose(temperature.name);

    await waitFor(() => expect(picker().value).toBe(""));
    expect(bodyRows()).toHaveLength(1);
    expect(stored()).toEqual([temperature.id]);
  });

  it("FDS-TWT-04.3, FDS-TWT-04.4, SDS-TWT-22, SDS-TWT-26, SDS-TWT-44 removes a tag with the remove button of its row", async () => {
    watch(temperature.id, pressure.id);
    stubTagService();
    renderAt("/tag-watch");
    await waitFor(() => expect(cellTexts().map((cells) => cells[0])).toEqual([temperature.name, pressure.name]));

    fireEvent.click(within(bodyRows()[0]).getByRole("button", { name: texts.remove }));

    await waitFor(() => expect(cellTexts().map((cells) => cells[0])).toEqual([pressure.name]));
    expect(stored()).toEqual([pressure.id]);
  });

  it("FDS-TWT-04.5, SDS-TWT-22, SDS-TWT-23, SDS-TWT-44 shows the watch list kept in the browser after a reload", async () => {
    stubTagService();
    renderAt("/tag-watch");
    await choose(speeds.name);
    await waitFor(() => expect(bodyRows()).toHaveLength(1));

    cleanup();
    renderAt("/tag-watch");

    await waitFor(() => expect(cellTexts()).toEqual([[speeds.name, "[1,2,3]", formatLocalTime(timestamp), texts.remove]]));
  });

  it("FDS-TWT-05.1, SDS-TWT-36, SDS-TWT-37, SDS-TWT-44 refreshes the values every 1 s while the view is shown", async () => {
    watch(temperature.id);
    const calls = stubTagService();
    const router = renderAt("/tag-watch");
    await waitFor(() => expect(cellTexts()[0][1]).toBe("21.5"));
    expect(valueCalls(calls).map((call) => call.url)).toEqual([`${valuesUrl}?tagId=${temperature.id}`]);

    tick(1000);
    expect(valueCalls(calls)).toHaveLength(2);
    await choose(pressure.name);
    await waitFor(() => expect(valueCalls(calls)).toHaveLength(3));
    expect(valueCalls(calls)[2].url).toBe(`${valuesUrl}?tagId=${temperature.id}&tagId=${pressure.id}`);
    tick(999);
    expect(valueCalls(calls)).toHaveLength(3);
    tick(1);
    expect(valueCalls(calls)).toHaveLength(4);

    await act(() => router.navigate("/"));
    tick(3000);
    expect(valueCalls(calls)).toHaveLength(4);
  });

  it("FDS-TWT-06.1, FDS-TWT-06.3, SDS-TWT-38, SDS-TWT-39, SDS-TWT-44 shows the unreachable message without the table until an ok answer", async () => {
    watch(temperature.id);
    let reachable = true;
    stubTagService(undefined, (ids) => (reachable ? answerValues(ids) : unreachable()));
    renderAt("/tag-watch");
    await waitFor(() => expect(cellTexts()[0]).toEqual([temperature.name, "21.5", formatLocalTime(timestamp), texts.remove]));
    reachable = false;
    tick(1000);

    await screen.findByText(texts.tagServiceUnreachable);
    expect(screen.queryByRole("grid")).toBeNull();
    reachable = true;
    tick(1000);

    await waitFor(() => expect(cellTexts()[0][1]).toBe("21.5"));
    expect(screen.queryByText(texts.tagServiceUnreachable)).toBeNull();
  });

  it("FDS-TWT-06.1, FDS-TWT-06.3, SDS-TWT-38, SDS-TWT-39, SDS-TWT-44 shows the unreachable message when the tag list cannot be loaded", async () => {
    stubTagService(unreachable);

    renderAt("/tag-watch");

    await screen.findByText(texts.tagServiceUnreachable);
    expect(screen.queryByText(texts.noWatchedTags)).toBeNull();
  });

  it("FDS-TWT-06.2, SDS-TWT-38, SDS-TWT-45, SDS-TWT-44 shows the request failed message inline without a toast", async () => {
    watch(temperature.id);
    let failing = false;
    stubTagService(undefined, (ids) => (failing ? json(500, {}) : answerValues(ids)));
    renderAt("/tag-watch");
    await waitFor(() => expect(cellTexts()[0][1]).toBe("21.5"));
    failing = true;
    tick(1000);

    await screen.findByText(texts.requestFailed);
    expect(screen.getAllByText(texts.requestFailed)).toHaveLength(1);
    expect(screen.getByRole("grid")).toBeTruthy();
    failing = false;
    tick(1000);

    await waitFor(() => expect(screen.queryByText(texts.requestFailed)).toBeNull());
  });

  it("FDS-TWT-06.4, SDS-TWT-38, SDS-TWT-45, SDS-TWT-49 shows one message after repeated failed polls", async () => {
    watch(temperature.id);
    const calls = stubTagService(undefined, () => json(500, {}));
    renderAt("/tag-watch");
    await waitFor(() => expect(cellTexts()[0][0]).toBe(temperature.name));
    tick(1000);
    await screen.findByText(texts.requestFailed);

    for (let poll = 0; poll < 3; poll++) {
      tick(1000);
      expect(valueCalls(calls)).toHaveLength(poll + 3);
    }

    // Lets the failed answers of the polls arrive.
    await act(() => new Promise((done) => setTimeout(done, 50)));
    expect(screen.getAllByText(texts.requestFailed)).toHaveLength(1);
  });

  it("FDS-TWT-04.8, SDS-TWT-25, SDS-TWT-46, SDS-TWT-49 refuses the 101st tag with the full message until the list changes", async () => {
    const hundred = Array.from({ length: 100 }, (_, index) => tagId(1000 + index));
    watch(...hundred);
    stubTagService(undefined, () => json(200, []));
    renderAt("/tag-watch");
    await waitFor(() => expect(bodyRows()).toHaveLength(100));

    await choose(temperature.name);

    await screen.findByText(texts.watchListFull);
    expect(bodyRows()).toHaveLength(100);
    expect(stored()).toEqual(hundred);
    fireEvent.click(within(bodyRows()[0]).getByRole("button", { name: texts.remove }));
    await waitFor(() => expect(screen.queryByText(texts.watchListFull)).toBeNull());
    await choose(temperature.name);
    await waitFor(() => expect(bodyRows()).toHaveLength(100));
    expect(screen.queryByText(texts.watchListFull)).toBeNull();
    expect(stored()).toEqual([...hundred.slice(1), temperature.id]);
  });

  it("FDS-TWT-04.9, SDS-TWT-47, SDS-TWT-49 offers only tags whose name contains the typed text and clears it on selection", async () => {
    stubTagService();
    renderAt("/tag-watch");
    await screen.findByText(texts.noWatchedTags);
    fireEvent.click(picker());
    await waitFor(() => expect(optionTexts()).toHaveLength(tags.length));

    fireEvent.change(picker(), { target: { value: "Line2.S" } });

    await waitFor(() => expect(optionTexts()).toEqual([speeds.name]));
    fireEvent.change(picker(), { target: { value: "e1." } });
    await waitFor(() => expect(optionTexts()).toEqual([temperature.name, pressure.name]));
    fireEvent.click(screen.getByRole("option", { name: pressure.name }));
    await waitFor(() => expect(picker().value).toBe(""));
    expect(stored()).toEqual([pressure.id]);
  });
});
