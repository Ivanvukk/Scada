import { cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, stubRoutes } from "@scada/ui-shared/fetchDouble";
import { device, tag, tagId } from "../api/testData";
import { cssOf } from "@scada/ui-shared/testCss";
import { texts } from "../texts";
import { renderAt } from "../testRender";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

/** Shown value of the item with the label. */
const value = (label: string) => screen.getByText(label).closest("dt")!.nextElementSibling!.textContent;

describe("TagDetailPage", () => {
  it("FDS-UI-05.3, SDS-UI-32 shows every item of the tag", async () => {
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`GET /api/tags/${tagId}`]: () => json(200, tag),
    });

    renderAt(`/tags/${tagId}`);

    expect(await screen.findByRole("heading", { level: 1, name: tag.name })).toBeTruthy();
    expect(value(texts.tagItems.name)).toBe(tag.name);
    expect(value(texts.tagItems.description)).toBe("Barrel temperature");
    expect(value(texts.tagItems.address)).toBe("ns=2;s=Temp");
    expect(value(texts.tagItems.rawMin)).toBe("");
    expect(value(texts.tagItems.scaledMax)).toBe("400");
    expect(value(texts.tagItems.deadband)).toBe("0.5");
    expect(screen.getAllByRole("term")).toHaveLength(Object.keys(texts.tagItems).length);
    expect(calls.map((call) => `${call.method} ${call.url}`).sort()).toEqual(["GET /api/devices", `GET /api/tags/${tagId}`]);
  });

  it("FDS-UI-05.3, SDS-UI-104 shows the tag name as title with Edit and Back to tags", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      "GET /api/tags": () => json(200, [tag]),
      [`GET /api/tags/${tagId}`]: () => json(200, tag),
    });
    const router = renderAt(`/tags/${tagId}`);

    const heading = await screen.findByRole("heading", { level: 1, name: tag.name });
    const edit = within(heading.parentElement!).getByRole("button", { name: texts.edit });
    const back = within(heading.parentElement!).getByRole("button", { name: texts.backToTags });
    expect(cssOf(edit)).toContain("var(--colorBrandBackground)");
    expect(cssOf(back)).not.toContain("var(--colorBrandBackground)");
    fireEvent.click(edit);
    await waitFor(() => expect(router.state.location.pathname).toBe(`/tags/${tagId}/edit`));

    await router.navigate(`/tags/${tagId}`);
    fireEvent.click(await screen.findByRole("button", { name: texts.backToTags }));
    expect(await screen.findByRole("heading", { level: 1, name: texts.tagList })).toBeTruthy();
    expect(router.state.location.pathname).toBe("/tags");
  });

  it("FDS-UI-05.3, SDS-UI-106 shows tag type, data access, and data type by name, and enabled as Yes or No", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`GET /api/tags/${tagId}`]: () => json(200, { ...tag, tagType: 3, dataAccess: 2, dataType: 6, isEnabled: false }),
    });

    renderAt(`/tags/${tagId}`);

    await screen.findByRole("heading", { level: 1, name: tag.name });
    expect(value(texts.tagItems.tagType)).toBe("Virtual");
    expect(value(texts.tagItems.dataAccess)).toBe("ReadWrite");
    expect(value(texts.tagItems.dataType)).toBe("Double");
    expect(value(texts.tagItems.isEnabled)).toBe(texts.no);
  });

  it("FDS-UI-05.5, FDS-UI-05.14, SDS-UI-107 shows the device name in place of the device ID, or device deleted", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`GET /api/tags/${tagId}`]: () => json(200, tag),
      "GET /api/tags/orphan": () => json(200, { ...tag, id: "orphan", deviceId: "0193a2b4-0000-7000-8000-0000000000ff" }),
    });
    const router = renderAt(`/tags/${tagId}`);

    await screen.findByRole("heading", { level: 1, name: tag.name });
    await waitFor(() => expect(value(texts.tagItems.deviceId)).toBe(device.name));

    await router.navigate("/tags/orphan");
    await waitFor(() => expect(value(texts.tagItems.deviceId)).toBe(texts.deviceDeleted));
  });

  it("FDS-UI-05.16, SDS-UI-121 shows no device for a tag without device, without a device lookup", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, []),
      [`GET /api/tags/${tagId}`]: () => json(200, { ...tag, deviceId: null }),
    });

    renderAt(`/tags/${tagId}`);

    await screen.findByRole("heading", { level: 1, name: tag.name });
    expect(value(texts.tagItems.deviceId)).toBe(texts.noDevice);
    expect(texts.noDevice).not.toBe(texts.deviceDeleted);
  });

  it("FDS-UI-05.3, SDS-UI-108 shows label and value in the two-column grid with the labels of texts.tagItems", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`GET /api/tags/${tagId}`]: () => json(200, tag),
    });

    renderAt(`/tags/${tagId}`);

    await screen.findByRole("heading", { level: 1, name: tag.name });
    const terms = screen.getAllByRole("term");
    expect(terms.map((term) => term.textContent)).toEqual(Object.values(texts.tagItems));
    const list = terms[0].closest("dl")!;
    expect(cssOf(list)).toContain("display: grid");
    expect(cssOf(list)).toContain("grid-template-columns: max-content 1fr");
    const label = within(terms[0]).getByText(texts.tagItems.name);
    expect(label.classList.contains("fui-Text")).toBe(true);
    expect(cssOf(label)).toContain("var(--fontWeightSemibold)");
    expect(value(texts.tagItems.scanRate)).toBe("1000");
    expect(texts.tagItems.scanRate).toBe("Scan rate (ms)");
  });

  it("FDS-UI-05.4, SDS-UI-32 shows that the tag does not exist on notFound", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device]), [`GET /api/tags/${tagId}`]: () => json(404, {}) });

    renderAt(`/tags/${tagId}`);

    expect(await screen.findByText(texts.tagNotFound)).toBeTruthy();
  });

  it("FDS-UI-11.2, SDS-UI-57 shows an error toast that the request failed on a server error", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device]), [`GET /api/tags/${tagId}`]: () => json(503, {}) });

    renderAt(`/tags/${tagId}`);

    expect(await screen.findByText(texts.requestFailed)).toBeTruthy();
  });
});
