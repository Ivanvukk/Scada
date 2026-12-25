import { act, cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, stubRoutes } from "@scada/ui-shared/fetchDouble";
import { device, tag } from "../api/testData";
import type { DeviceDto, TagDto } from "../api/types";
import { cssOf } from "@scada/ui-shared/testCss";
import { texts } from "../texts";
import { renderAt } from "../testRender";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const named = (name: string, index = 0): TagDto => ({ ...tag, id: `id-${index}-${name}`, name });
const otherDevice: DeviceDto = { ...device, id: "0193a2b4-0000-7000-8000-000000000009", name: "Press 2" };

/** Names in the body rows of the grid, top to bottom. */
async function shownNames(): Promise<string[]> {
  const grid = await screen.findByRole("grid");
  return within(grid)
    .getAllByRole("link")
    .map((link) => link.textContent ?? "");
}

/** Text of the cells of the body row that holds the tag name. */
function rowOf(name: string): string[] {
  const row = screen.getByRole("link", { name }).closest('[role="row"]')!;
  return within(row as HTMLElement)
    .getAllByRole("gridcell")
    .map((cell) => cell.textContent ?? "");
}

describe("TagListPage", () => {
  it("FDS-UI-05.1, FDS-UI-05.2, SDS-UI-26 shows every tag with name and enabled flag, including tags of deleted devices", async () => {
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      "GET /api/tags": () =>
        json(200, [tag, { ...named("ORPHAN", 1), deviceId: "0193a2b4-0000-7000-8000-0000000000ff", isEnabled: false }]),
    });

    renderAt("/tags");

    const grid = await screen.findByRole("grid");
    const header = within(grid).getAllByRole("row")[0];
    expect(within(header).getByText(texts.tagItems.name)).toBeTruthy();
    expect(within(header).getByText(texts.tagItems.isEnabled)).toBeTruthy();
    expect(await shownNames()).toEqual(["ORPHAN", "PRESS_1_TEMP"]);
    expect(rowOf("PRESS_1_TEMP")).toContain(texts.yes);
    expect(rowOf("ORPHAN")).toContain(texts.no);
    expect(calls.map((call) => `${call.method} ${call.url}`).sort()).toEqual(["GET /api/devices", "GET /api/tags"]);
  });

  it("FDS-UI-05.5, FDS-UI-05.14, SDS-UI-27 shows the device name of each tag, or device deleted", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      "GET /api/tags": () => json(200, [tag, { ...named("ORPHAN", 1), deviceId: "0193a2b4-0000-7000-8000-0000000000ff" }]),
    });

    renderAt("/tags");

    await screen.findByRole("grid");
    await waitFor(() => expect(rowOf("PRESS_1_TEMP")).toContain("Press 1"));
    expect(rowOf("ORPHAN")).toContain(texts.deviceDeleted);
    expect(texts.deviceDeleted).toBe("Device deleted");
  });

  it("FDS-UI-05.15, FDS-UI-05.5, SDS-UI-122, SDS-UI-27 shows no device for a tag without device, distinct from device deleted", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      "GET /api/tags": () =>
        json(200, [
          tag,
          { ...named("LOOSE", 1), deviceId: null },
          { ...named("ORPHAN", 2), deviceId: "0193a2b4-0000-7000-8000-0000000000ff" },
        ]),
    });

    renderAt("/tags");

    await screen.findByRole("grid");
    await waitFor(() => expect(rowOf("PRESS_1_TEMP")).toContain("Press 1"));
    expect(rowOf("LOOSE")).toContain(texts.noDevice);
    expect(rowOf("LOOSE")).not.toContain(texts.deviceDeleted);
    expect(rowOf("ORPHAN")).toContain(texts.deviceDeleted);
    expect(texts.noDevice).toBe("No device");
  });

  it("FDS-UI-05.7, SDS-UI-131, SDS-UI-132, SDS-UI-128 starts with All devices from GET /api/tags, a selected device lists only its tags from GET /api/devices/{deviceId}/tags", async () => {
    const otherTag = { ...named("PRESS_2_TEMP", 2), deviceId: otherDevice.id };
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device, otherDevice]),
      "GET /api/tags": () => json(200, [tag, otherTag]),
      [`GET /api/devices/${otherDevice.id}/tags`]: () => json(200, [otherTag]),
    });
    renderAt("/tags");
    expect(await shownNames()).toEqual(["PRESS_1_TEMP", "PRESS_2_TEMP"]);
    expect(calls.filter((call) => call.url.includes("tags")).map((call) => call.url)).toEqual(["/api/tags"]);
    expect(screen.getByRole("combobox", { name: texts.tagDevice }).textContent).toBe(texts.allDevices);

    fireEvent.click(screen.getByRole("combobox", { name: texts.tagDevice }));
    expect((await screen.findAllByRole("option"))[0].textContent).toBe(texts.allDevices);
    fireEvent.click(await screen.findByRole("option", { name: "Press 2" }));

    await waitFor(async () => expect(await shownNames()).toEqual(["PRESS_2_TEMP"]));
    expect(calls.at(-1)).toMatchObject({ method: "GET", url: `/api/devices/${otherDevice.id}/tags` });
  });

  it("FDS-UI-05.13, FDS-UI-05.15, SDS-UI-131, SDS-UI-132, SDS-UI-128, SDS-UI-135 No device filter shows only device-less tags", async () => {
    const loose = { ...named("LOOSE", 1), deviceId: null };
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device, otherDevice]),
      "GET /api/tags": () => json(200, [tag, loose]),
    });
    renderAt("/tags");
    expect(await shownNames()).toEqual(["LOOSE", "PRESS_1_TEMP"]);

    fireEvent.click(screen.getByRole("combobox", { name: texts.tagDevice }));
    expect((await screen.findAllByRole("option")).map((option) => option.textContent)).toEqual([
      texts.allDevices,
      "No device",
      "Press 1",
      "Press 2",
    ]);
    fireEvent.click(await screen.findByRole("option", { name: texts.noDevice }));

    await waitFor(async () => expect(await shownNames()).toEqual(["LOOSE"]));
    expect(rowOf("LOOSE")).toContain("No device");
    expect(screen.getByRole("combobox", { name: texts.tagDevice }).textContent).toBe(texts.noDevice);
    expect(calls.filter((call) => call.url.includes("tags")).map((call) => call.url)).toEqual(["/api/tags", "/api/tags"]);
  });

  it("FDS-UI-05.1, SDS-UI-103 shows the title Tags with the primary action New tag that opens /tags/new", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device]), "GET /api/tags": () => json(200, [tag]) });
    const router = renderAt("/tags");

    const heading = await screen.findByRole("heading", { level: 1, name: texts.tagList });
    const button = within(heading.parentElement!).getByRole("button", { name: texts.tagNew });
    expect(cssOf(button)).toContain("var(--colorBrandBackground)");

    fireEvent.click(button);
    expect(await screen.findByRole("heading", { level: 1, name: texts.tagNew })).toBeTruthy();
    expect(router.state.location.pathname).toBe("/tags/new");
  });

  it("FDS-UI-05.1, SDS-UI-105 shows the enabled flag as Yes or No", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      "GET /api/tags": () => json(200, [tag, { ...named("OFF", 1), isEnabled: false }]),
    });

    renderAt("/tags");

    await screen.findByRole("grid");
    expect(rowOf("PRESS_1_TEMP")).toContain("Yes");
    expect(rowOf("OFF")).toContain("No");
  });

  it("FDS-UI-05.8, SDS-UI-29 sorts the tags by name with an ordinal comparison", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      "GET /api/tags": () => json(200, ["b", "B", "a", "Z", "Ä"].map(named)),
    });

    renderAt("/tags");

    expect(await shownNames()).toEqual(["B", "Z", "a", "b", "Ä"]);
  });

  it("FDS-UI-05.9, SDS-UI-30 shows 100 tags per page with previous and next buttons", async () => {
    const tags = Array.from({ length: 250 }, (_, i) => named(`T${String(i).padStart(3, "0")}`, i));
    stubRoutes({ "GET /api/devices": () => json(200, [device]), "GET /api/tags": () => json(200, tags) });
    renderAt("/tags");
    const previous = () => screen.getByRole("button", { name: texts.previousPage });
    const next = () => screen.getByRole("button", { name: texts.nextPage });

    let names = await shownNames();
    expect(names).toHaveLength(100);
    expect(names[0]).toBe("T000");
    expect(previous()).toHaveProperty("disabled", true);

    fireEvent.click(next());
    names = await shownNames();
    expect(names).toHaveLength(100);
    expect(names[0]).toBe("T100");

    fireEvent.click(next());
    names = await shownNames();
    expect(names).toHaveLength(50);
    expect(names[0]).toBe("T200");
    expect(next()).toHaveProperty("disabled", true);

    fireEvent.click(previous());
    expect((await shownNames())[0]).toBe("T100");
  });

  it("FDS-UI-05.10, SDS-UI-31 shows that no tag is stored for an empty list", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device]), "GET /api/tags": () => json(200, []) });

    renderAt("/tags");

    expect(await screen.findByText(texts.noTagStored)).toBeTruthy();
    expect(screen.queryByRole("grid")).toBeNull();
  });

  it("FDS-UI-05.3, SDS-UI-32 opens the tag detail from the list", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      "GET /api/tags": () => json(200, [tag]),
      [`GET /api/tags/${tag.id}`]: () => json(200, tag),
    });
    const router = renderAt("/tags");

    fireEvent.click(await screen.findByRole("link", { name: tag.name }));

    expect(await screen.findByRole("heading", { level: 1, name: tag.name })).toBeTruthy();
    expect(router.state.location.pathname).toBe(`/tags/${tag.id}`);
  });

  it("FDS-UI-07.4, SDS-UI-38 asks for confirmation naming the tag before it sends the delete", async () => {
    const calls = stubRoutes({ "GET /api/devices": () => json(200, [device]), "GET /api/tags": () => json(200, [tag]) });
    renderAt("/tags");

    fireEvent.click(await screen.findByRole("button", { name: texts.delete }));

    const dialog = await screen.findByRole("dialog");
    expect(within(dialog).getByText(texts.deleteTagQuestion(tag.name))).toBeTruthy();
    expect(calls.filter((call) => call.method === "DELETE")).toEqual([]);

    fireEvent.click(within(dialog).getByRole("button", { name: texts.cancel }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(calls.filter((call) => call.method === "DELETE")).toEqual([]);
  });

  it("FDS-UI-07.1, FDS-UI-07.4, SDS-UI-38 sends DELETE after confirmation and reloads the list without the tag", async () => {
    let stored = [tag, named("PRESS_1_PRESSURE", 2)];
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      "GET /api/tags": () => json(200, stored),
      [`DELETE /api/tags/${tag.id}`]: () => {
        stored = stored.filter((t) => t.id !== tag.id);
        return new Response(null, { status: 204 });
      },
    });
    renderAt("/tags");
    await screen.findByText(tag.name);

    fireEvent.click(screen.getAllByRole("button", { name: texts.delete })[1]);
    fireEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: texts.delete }));

    await waitFor(() => expect(screen.queryByText(tag.name)).toBeNull());
    expect(await shownNames()).toEqual(["PRESS_1_PRESSURE"]);
    expect(calls.filter((call) => call.url.includes("/tags")).map((call) => `${call.method} ${call.url}`)).toEqual([
      "GET /api/tags",
      `DELETE /api/tags/${tag.id}`,
      "GET /api/tags",
    ]);
  });

  it("FDS-UI-07.2, SDS-UI-39 shows that the tag does not exist when the delete result is notFound", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      "GET /api/tags": () => json(200, [tag]),
      [`DELETE /api/tags/${tag.id}`]: () => json(404, {}),
    });
    renderAt("/tags");

    fireEvent.click(await screen.findByRole("button", { name: texts.delete }));
    fireEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: texts.delete }));

    expect(await screen.findByText(texts.tagNotFound)).toBeTruthy();
  });

  it("FDS-UI-07.3, SDS-UI-40 keeps the tags of a deleted device in the list from GET /api/tags", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, []), "GET /api/tags": () => json(200, [tag]) });

    renderAt("/tags");

    expect(await shownNames()).toEqual([tag.name]);
    await waitFor(() => expect(rowOf(tag.name)).toContain(texts.deviceDeleted));
  });

  it("FDS-UI-11.1, SDS-UI-46 shows that the configuration cannot be reached when the list load gets no response", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.reject(new TypeError("Failed to fetch"))));

    renderAt("/tags");

    expect(await screen.findByText(texts.configurationUnreachable)).toBeTruthy();
  });
});

/** Switches the tag list to the Tree view and returns the tree. */
async function openTree(): Promise<HTMLElement> {
  fireEvent.click(await screen.findByRole("tab", { name: texts.treeView }));
  return screen.findByRole("tree");
}

/** Top-level items of the tree. */
function topItems(tree: HTMLElement): HTMLElement[] {
  return within(tree)
    .getAllByRole("treeitem")
    .filter((item) => item.getAttribute("aria-level") === "1");
}

describe("TagListPage tree", () => {
  it("FDS-UI-15.1, FDS-UI-15.6, SDS-UI-166 opens in the List view with List and Tree tabs", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device]), "GET /api/tags": () => json(200, [tag]) });
    renderAt("/tags");

    expect(await shownNames()).toEqual([tag.name]);
    expect(screen.getByRole("tab", { name: texts.listView }).getAttribute("aria-selected")).toBe("true");
    expect(screen.getByRole("tab", { name: texts.treeView }).getAttribute("aria-selected")).toBe("false");
    expect(screen.queryByRole("tree")).toBeNull();
    expect([texts.listView, texts.treeView]).toEqual(["List", "Tree"]);
  });

  it("FDS-UI-15.2, FDS-UI-15.7, FDS-UI-15.5, SDS-UI-169, SDS-UI-170 shows collapsed top branches, expanding reaches a leaf that opens the tag", async () => {
    const nested = { ...tag, name: "Line1.Press.Temp" };
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      "GET /api/tags": () => json(200, [nested, named("Solo", 1)]),
      [`GET /api/tags/${tag.id}`]: () => json(200, nested),
    });
    const router = renderAt("/tags");
    await shownNames();

    const tree = await openTree();
    expect(screen.queryByRole("grid")).toBeNull();
    const top = topItems(tree);
    expect(top.map((item) => item.textContent)).toEqual(["Line1", "Solo"]);
    expect(top[0].getAttribute("aria-expanded")).toBe("false");
    expect(within(tree).queryByText("Press")).toBeNull();

    fireEvent.click(top[0]);
    const press = await within(tree).findByRole("treeitem", { name: "Press" });
    expect(press.getAttribute("aria-expanded")).toBe("false");
    fireEvent.click(press);
    fireEvent.click(await within(tree).findByRole("link", { name: "Temp" }));

    expect(await screen.findByRole("heading", { level: 1, name: nested.name })).toBeTruthy();
    expect(router.state.location.pathname).toBe(`/tags/${tag.id}`);
  });

  it("FDS-UI-15.3, SDS-UI-169 shows every loaded tag without paging", async () => {
    const tags = Array.from({ length: 150 }, (_, i) => named(`T${String(i).padStart(3, "0")}`, i));
    stubRoutes({ "GET /api/devices": () => json(200, [device]), "GET /api/tags": () => json(200, tags) });
    renderAt("/tags");
    await shownNames();

    const tree = await openTree();

    expect(within(tree).getAllByRole("link")).toHaveLength(150);
    expect(screen.queryByRole("button", { name: texts.nextPage })).toBeNull();
  });

  it("FDS-UI-15.3, SDS-UI-169, SDS-UI-132 applies the device selector in the Tree view", async () => {
    const otherTag = { ...named("PRESS_2_TEMP", 2), deviceId: otherDevice.id };
    stubRoutes({
      "GET /api/devices": () => json(200, [device, otherDevice]),
      "GET /api/tags": () => json(200, [tag, otherTag]),
      [`GET /api/devices/${otherDevice.id}/tags`]: () => json(200, [otherTag]),
    });
    renderAt("/tags");
    await shownNames();
    const tree = await openTree();
    expect(within(tree).getAllByRole("link").map((link) => link.textContent)).toEqual(["PRESS_1_TEMP", "PRESS_2_TEMP"]);

    fireEvent.click(screen.getByRole("combobox", { name: texts.tagDevice }));
    fireEvent.click(await screen.findByRole("option", { name: "Press 2" }));

    await waitFor(() =>
      expect(within(screen.getByRole("tree")).getAllByRole("link").map((link) => link.textContent)).toEqual(["PRESS_2_TEMP"]),
    );
  });
});

describe("TagListPage device change", () => {
  it("FDS-UI-05.7, SDS-UI-127, SDS-UI-128 keeps the tags of the selected device when a late answer for the previous selection arrives", async () => {
    const otherTag = { ...named("PRESS_2_TEMP", 2), deviceId: otherDevice.id };
    let answerAll: (response: Response) => void = () => {};
    stubRoutes({ "GET /api/devices": () => json(200, [device, otherDevice]) });
    const routed = globalThis.fetch;
    vi.stubGlobal(
      "fetch",
      vi.fn((url: string, init?: RequestInit) =>
        url === "/api/tags"
          ? new Promise<Response>((resolve) => {
              answerAll = resolve;
            })
          : url === `/api/devices/${otherDevice.id}/tags`
            ? Promise.resolve(json(200, [otherTag]))
            : routed(url, init),
      ),
    );
    renderAt("/tags");

    fireEvent.click(screen.getByRole("combobox", { name: texts.tagDevice }));
    fireEvent.click(await screen.findByRole("option", { name: "Press 2" }));
    expect(await shownNames()).toEqual(["PRESS_2_TEMP"]);

    // The late body is a resolved promise, so act drains the whole late answer before it returns.
    const late = json(200, [tag, otherTag]);
    const body = await late.clone().text();
    await act(async () => answerAll(Object.assign(late, { text: () => Promise.resolve(body) })));

    expect(await shownNames()).toEqual(["PRESS_2_TEMP"]);
  });
});
