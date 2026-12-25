import { cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, stubRoutes } from "@scada/ui-shared/fetchDouble";
import { device, deviceId, tag, tagId } from "../api/testData";
import type { DeviceDto } from "../api/types";
import { texts } from "../texts";
import { cssOf } from "@scada/ui-shared/testCss";
import { renderAt } from "../testRender";
import type { TagPrefill } from "../devices/tagPrefill";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const { id: _id, ...stored } = tag;
const { deviceId: _deviceId, ...posted } = stored;
const labels = texts.tagItems;
const otherDevice: DeviceDto = { ...device, id: "0193a2b4-0000-7000-8000-000000000009", name: "Press 2" };
const input = (label: string) => screen.getByLabelText(label, { selector: "input" }) as HTMLInputElement;
const type = (label: string, value: string) => fireEvent.change(input(label), { target: { value } });
const save = () => fireEvent.click(screen.getByRole("button", { name: texts.save }));
const deviceSelector = () => screen.getByRole("combobox", { name: labels.deviceId });
const dropdown = (label: string) => screen.getByRole("combobox", { name: label });
/** Tag items offered as Dropdowns of names, with the names of the test tag's values. */
const enumItems = ["tagType", "dataAccess", "dataType"] as const;
const storedNames = { tagType: "Input", dataAccess: "ReadOnly", dataType: "Double" };

/** Selects the option of the name in the Dropdown of the label. */
async function select(label: string, name: string) {
  fireEvent.click(dropdown(label));
  fireEvent.click(await screen.findByRole("option", { name }));
}

/** Selects the device of the name in the device selector. */
async function selectDevice(name: string) {
  fireEvent.click(deviceSelector());
  fireEvent.click(await screen.findByRole("option", { name }));
}

/** Fills every input of the new tag form with the items of the test tag. */
async function fillNewForm() {
  await selectDevice(device.name);
  for (const [item, value] of Object.entries(stored)) {
    if (item !== "deviceId" && item !== "isEnabled" && !enumItems.includes(item as (typeof enumItems)[number])) {
      type(labels[item as keyof typeof labels], value === null ? "" : String(value));
    }
  }
  for (const item of enumItems) {
    await select(labels[item], storedNames[item]);
  }
  fireEvent.click(input(labels.isEnabled));
}

describe("TagForm", () => {
  it("FDS-UI-06.1, FDS-UI-09.1, SDS-UI-133, SDS-UI-134 offers inputs, number inputs for numbers, a device selector, and an enabled switch", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device, otherDevice]) });

    renderAt("/tags/new");

    await screen.findByRole("heading", { level: 1, name: texts.tagNew });
    for (const [item, label] of Object.entries(labels)) {
      const control = screen.getByLabelText(label, { selector: "input, button[role=combobox]" });
      expect(control.closest(".fui-Field")).not.toBeNull();
      if (item !== "deviceId" && item !== "isEnabled" && !enumItems.includes(item as (typeof enumItems)[number])) {
        expect(control.closest(".fui-Input")).not.toBeNull();
      }
    }
    expect(input(labels.isEnabled).getAttribute("role")).toBe("switch");
    expect(input(labels.isEnabled).closest(".fui-Switch")).not.toBeNull();
    for (const item of ["rawMin", "rawMax", "scaledMin", "scaledMax", "decimalPlaces", "scanRate", "deadband"] as const) {
      expect(input(labels[item]).type).toBe("number");
    }
    for (const item of ["name", "description", "address", "engineeringUnit"] as const) {
      expect(input(labels[item]).type).toBe("text");
    }
    fireEvent.click(deviceSelector());
    expect((await screen.findAllByRole("option")).map((option) => option.textContent)).toEqual([
      texts.noDevice,
      "Press 1",
      "Press 2",
    ]);
  });

  it("FDS-UI-06.2, SDS-UI-34 posts the new tag to the selected device and shows the stored tag", async () => {
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`POST /api/devices/${deviceId}/tags`]: () => json(201, { ...tag, description: "As stored" }),
    });
    const router = renderAt("/tags/new");
    await screen.findByRole("heading", { level: 1, name: texts.tagNew });

    await fillNewForm();
    save();

    expect(await screen.findByRole("heading", { level: 1, name: tag.name })).toBeTruthy();
    expect(await screen.findByText("As stored")).toBeTruthy();
    expect(router.state.location.pathname).toBe(`/tags/${tagId}`);
    const writes = calls.filter((call) => call.method !== "GET");
    expect(writes).toHaveLength(1);
    expect(writes[0]).toMatchObject({ method: "POST", url: `/api/devices/${deviceId}/tags` });
    expect(writes[0].body).toEqual(posted);
    expect(calls.filter((call) => call.url === `/api/tags/${tagId}`)).toEqual([]);
  });

  it("FDS-UI-06.3, FDS-UI-06.5, SDS-UI-35 fills every input from the stored tag with the stored device selected", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device, otherDevice]),
      [`GET /api/tags/${tagId}`]: () => json(200, tag),
    });

    renderAt(`/tags/${tagId}/edit`);

    await waitFor(() => expect(input(labels.name).value).toBe(tag.name));
    await waitFor(() => expect(deviceSelector().textContent).toBe(device.name));
    for (const [item, value] of Object.entries(stored)) {
      if (item !== "deviceId" && item !== "isEnabled" && !enumItems.includes(item as (typeof enumItems)[number])) {
        expect(input(labels[item as keyof typeof labels]).value).toBe(value === null ? "" : String(value));
      }
    }
    for (const item of enumItems) {
      expect(dropdown(labels[item]).textContent).toBe(storedNames[item]);
    }
    expect(input(labels.isEnabled).checked).toBe(true);
    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe(texts.tagEdit);
  });

  it("FDS-UI-06.4, FDS-UI-06.5, SDS-UI-36 puts every item with the selected device and shows the stored tag", async () => {
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device, otherDevice]),
      [`GET /api/tags/${tagId}`]: () => json(200, tag),
      [`PUT /api/tags/${tagId}`]: () => json(200, { ...tag, name: "PRESS_2_TEMP", deviceId: otherDevice.id }),
    });
    const router = renderAt(`/tags/${tagId}/edit`);
    await waitFor(() => expect(deviceSelector().textContent).toBe(device.name));

    type(labels.name, "PRESS_2_TEMP");
    await selectDevice(otherDevice.name);
    save();

    expect(await screen.findByRole("heading", { level: 1, name: "PRESS_2_TEMP" })).toBeTruthy();
    expect(router.state.location.pathname).toBe(`/tags/${tagId}`);
    const puts = calls.filter((call) => call.method === "PUT");
    expect(puts).toEqual([
      expect.objectContaining({
        url: `/api/tags/${tagId}`,
        body: { ...stored, name: "PRESS_2_TEMP", deviceId: otherDevice.id },
      }),
    ]);
  });

  it("FDS-UI-09.2, SDS-UI-36 sends every stored item unchanged when only the enabled flag changes", async () => {
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`GET /api/tags/${tagId}`]: () => json(200, tag),
      [`PUT /api/tags/${tagId}`]: () => json(200, { ...tag, isEnabled: false }),
    });
    renderAt(`/tags/${tagId}/edit`);
    await waitFor(() => expect(input(labels.isEnabled).checked).toBe(true));

    fireEvent.click(input(labels.isEnabled));
    save();

    await screen.findByRole("heading", { level: 1, name: tag.name });
    expect(calls.find((call) => call.method === "PUT")?.body).toEqual({ ...stored, isEnabled: false });
  });

  it("FDS-UI-06.6, SDS-UI-37 shows that the device does not exist when the create result is notFound", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`POST /api/devices/${deviceId}/tags`]: () => json(404, {}),
    });
    renderAt("/tags/new");
    await selectDevice(device.name);
    type(labels.name, "PRESS_1_TEMP");

    save();

    expect(await screen.findByText(texts.deviceNotFound)).toBeTruthy();
    expect(input(labels.name).value).toBe("PRESS_1_TEMP");
  });

  it("FDS-UI-10.3, SDS-UI-43 shows that the request is invalid on an invalid result", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`POST /api/devices/${deviceId}/tags`]: () => json(400, {}),
    });
    renderAt("/tags/new");
    await selectDevice(device.name);

    save();

    expect(await screen.findByText(texts.requestInvalid)).toBeTruthy();
  });

  it("FDS-UI-10.1, FDS-UI-10.2, FDS-UI-10.5, SDS-UI-41, SDS-UI-42, SDS-UI-44 shows reported errors and keeps the entered values", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`GET /api/tags/${tagId}`]: () => json(200, tag),
      [`PUT /api/tags/${tagId}`]: () => json(422, { errors: { scanRate: ["The item must be greater than 0."] } }),
    });
    renderAt(`/tags/${tagId}/edit`);
    await waitFor(() => expect(input(labels.name).value).toBe(tag.name));

    type(labels.scanRate, "0");
    save();

    expect(await screen.findByText(texts.configurationError(texts.tagItems.scanRate, "The item must be greater than 0."))).toBeTruthy();
    expect(input(labels.scanRate).getAttribute("aria-invalid")).toBe("true");
    expect(input(labels.scanRate).value).toBe("0");
    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe(texts.tagEdit);
  });

  it("FDS-UI-10.6, SDS-UI-45, SDS-UI-120 sends an empty form without own checks", async () => {
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`POST /api/devices/${deviceId}/tags`]: () => json(422, { errors: { name: ["The item is required."] } }),
    });
    renderAt("/tags/new");
    await selectDevice(device.name);

    save();

    await screen.findByText(texts.configurationError(texts.tagItems.name, "The item is required."));
    expect(calls.find((call) => call.method === "POST")?.body).toEqual({
      name: "",
      description: "",
      tagType: null,
      dataAccess: null,
      dataType: null,
      isEnabled: false,
      address: "",
      engineeringUnit: "",
      rawMin: null,
      rawMax: null,
      scaledMin: null,
      scaledMax: null,
      decimalPlaces: null,
      scanRate: null,
      deadband: null,
    });
  });

  it("FDS-UI-06.7, SDS-UI-109 Cancel on a new tag returns to the previous screen and sends nothing", async () => {
    const calls = stubRoutes({ "GET /api/devices": () => json(200, [device]), "GET /api/tags": () => json(200, [tag]) });
    const router = renderAt("/tags");
    fireEvent.click(await screen.findByRole("button", { name: texts.tagNew }));
    await screen.findByRole("heading", { level: 1, name: texts.tagNew });
    type(labels.name, "PRESS_9");

    fireEvent.click(screen.getByRole("button", { name: texts.cancel }));

    expect(await screen.findByRole("heading", { level: 1, name: texts.tagList })).toBeTruthy();
    expect(router.state.location.pathname).toBe("/tags");
    expect(calls.filter((call) => call.method !== "GET")).toEqual([]);
  });

  it("FDS-UI-06.7, SDS-UI-109 Cancel on edit returns to the previous screen and sends nothing", async () => {
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`GET /api/tags/${tagId}`]: () => json(200, tag),
    });
    const router = renderAt(`/tags/${tagId}`);
    fireEvent.click(await screen.findByRole("button", { name: texts.edit }));
    await waitFor(() => expect(input(labels.name).value).toBe(tag.name));
    type(labels.name, "PRESS_9");

    fireEvent.click(screen.getByRole("button", { name: texts.cancel }));

    expect(await screen.findByRole("heading", { level: 1, name: tag.name })).toBeTruthy();
    expect(router.state.location.pathname).toBe(`/tags/${tagId}`);
    expect(calls.filter((call) => call.method !== "GET")).toEqual([]);
  });
  it("FDS-UI-06.1, SDS-UI-114 offers tag type, data access, and data type as Dropdowns of names and sends the numbers", async () => {
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`POST /api/devices/${deviceId}/tags`]: () => json(422, { errors: { name: ["The item is required."] } }),
    });
    renderAt("/tags/new");
    await selectDevice(device.name);

    const options: Record<(typeof enumItems)[number], string[]> = {
      tagType: ["Input", "Output", "Calculated", "Virtual"],
      dataAccess: ["ReadOnly", "WriteOnly", "ReadWrite"],
      dataType: ["Boolean", "Byte", "Int16", "Int32", "Int64", "Float", "Double", "String", "Json", "UInt16", "UInt32", "UInt64"],
    };
    for (const item of enumItems) {
      expect(dropdown(labels[item]).closest(".fui-Dropdown")).not.toBeNull();
      fireEvent.click(dropdown(labels[item]));
      expect((await screen.findAllByRole("option")).map((option) => option.textContent)).toEqual(options[item]);
      fireEvent.click(dropdown(labels[item]));
      await waitFor(() => expect(screen.queryAllByRole("option")).toEqual([]));
    }
    await select(labels.tagType, "Virtual");
    await select(labels.dataAccess, "ReadWrite");
    await select(labels.dataType, "Json");
    expect(dropdown(labels.dataType).textContent).toBe("Json");
    save();

    await screen.findByText(texts.configurationError(texts.tagItems.name, "The item is required."));
    expect(calls.find((call) => call.method === "POST")?.body).toMatchObject({ tagType: 3, dataAccess: 2, dataType: 8 });
  });

  it("FDS-UI-06.9, SDS-UI-123, SDS-UI-125 posts a new tag without a selected device to POST /api/tags without deviceId", async () => {
    const created = { ...tag, deviceId: null };
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      "POST /api/tags": () => json(201, created),
    });
    const router = renderAt("/tags/new");
    await screen.findByRole("heading", { level: 1, name: texts.tagNew });
    expect(deviceSelector().textContent).toBe(texts.noDevice);

    type(labels.name, tag.name);
    save();

    expect(await screen.findByRole("heading", { level: 1, name: tag.name })).toBeTruthy();
    expect(router.state.location.pathname).toBe(`/tags/${tagId}`);
    const posts = calls.filter((call) => call.method === "POST");
    expect(posts).toHaveLength(1);
    expect(posts[0].url).toBe("/api/tags");
    expect(posts[0].body).not.toHaveProperty("deviceId");
    expect(posts[0].body).toMatchObject({ name: tag.name });
  });

  it("FDS-UI-06.9, SDS-UI-123, SDS-UI-125 posts to POST /api/tags when no device is chosen again after a device", async () => {
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      "POST /api/tags": () => json(422, { errors: { name: ["The item is required."] } }),
    });
    renderAt("/tags/new");
    await selectDevice(device.name);
    await selectDevice(texts.noDevice);

    save();

    await screen.findByText(texts.configurationError(texts.tagItems.name, "The item is required."));
    expect(calls.filter((call) => call.method === "POST").map((call) => call.url)).toEqual(["/api/tags"]);
  });

  it("FDS-UI-06.5, FDS-UI-06.10, SDS-UI-125 offers no device first and selects it for a stored deviceId of null", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device, otherDevice]),
      [`GET /api/tags/${tagId}`]: () => json(200, { ...tag, deviceId: null }),
    });

    renderAt(`/tags/${tagId}/edit`);

    await waitFor(() => expect(input(labels.name).value).toBe(tag.name));
    expect(deviceSelector().textContent).toBe(texts.noDevice);
    fireEvent.click(deviceSelector());
    const options = await screen.findAllByRole("option");
    expect(options.map((option) => option.textContent)).toEqual([texts.noDevice, "Press 1", "Press 2"]);
    expect(options[0].getAttribute("aria-selected")).toBe("true");
    expect(texts.noDevice).toBe("No device");
  });

  it("FDS-UI-06.10, FDS-UI-06.5, SDS-UI-124 puts deviceId null when no device is selected on edit", async () => {
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`GET /api/tags/${tagId}`]: () => json(200, tag),
      [`PUT /api/tags/${tagId}`]: () => json(200, { ...tag, deviceId: null }),
    });
    renderAt(`/tags/${tagId}/edit`);
    await waitFor(() => expect(deviceSelector().textContent).toBe(device.name));

    await selectDevice(texts.noDevice);
    save();

    expect(await screen.findByRole("heading", { level: 1, name: tag.name })).toBeTruthy();
    const puts = calls.filter((call) => call.method === "PUT");
    expect(puts).toEqual([expect.objectContaining({ url: `/api/tags/${tagId}`, body: { ...stored, deviceId: null } })]);
  });

  it("FDS-UI-06.10, SDS-UI-124 keeps sending deviceId null for a stored tag without device", async () => {
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`GET /api/tags/${tagId}`]: () => json(200, { ...tag, deviceId: null }),
      [`PUT /api/tags/${tagId}`]: () => json(200, { ...tag, deviceId: null, isEnabled: false }),
    });
    renderAt(`/tags/${tagId}/edit`);
    await waitFor(() => expect(input(labels.name).value).toBe(tag.name));

    fireEvent.click(input(labels.isEnabled));
    save();

    await waitFor(() => expect(calls.filter((call) => call.method === "PUT")).toHaveLength(1));
    const put = calls.find((call) => call.method === "PUT")!;
    expect(put.body).toHaveProperty("deviceId", null);
    expect(put.body).toEqual({ ...stored, deviceId: null, isEnabled: false });
  });

  it("FDS-UI-06.8, SDS-UI-116 shows that the tag does not exist when the edit load is notFound", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`GET /api/tags/${tagId}`]: () => json(404, {}),
    });

    renderAt(`/tags/${tagId}/edit`);

    expect(await screen.findByText(texts.tagNotFound)).toBeTruthy();
    expect(screen.queryByText(texts.deviceNotFound)).toBeNull();
  });

  it("FDS-UI-06.8, SDS-UI-116 shows that the tag does not exist when the update result is notFound", async () => {
    stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`GET /api/tags/${tagId}`]: () => json(200, tag),
      [`PUT /api/tags/${tagId}`]: () => json(404, {}),
    });
    renderAt(`/tags/${tagId}/edit`);
    await waitFor(() => expect(input(labels.name).value).toBe(tag.name));
    expect(screen.queryByText(texts.tagNotFound)).toBeNull();

    type(labels.name, "PRESS_9");
    save();

    expect(await screen.findByText(texts.tagNotFound)).toBeTruthy();
    expect(screen.queryByText(texts.deviceNotFound)).toBeNull();
    expect(input(labels.name).value).toBe("PRESS_9");
  });

  it("FDS-UI-06.1, SDS-UI-117 shows the title New tag or Edit tag without header actions", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device]), [`GET /api/tags/${tagId}`]: () => json(200, tag) });
    renderAt("/tags/new");

    const heading = await screen.findByRole("heading", { level: 1, name: texts.tagNew });
    expect(within(heading.parentElement!).queryAllByRole("button")).toEqual([]);
    cleanup();

    renderAt(`/tags/${tagId}/edit`);
    const editHeading = await screen.findByRole("heading", { level: 1, name: texts.tagEdit });
    expect(within(editHeading.parentElement!).queryAllByRole("button")).toEqual([]);
  });

  it("FDS-UI-06.1, SDS-UI-118 lays out the fields in one column of at most 640 px with a spacingVerticalM gap", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device]) });
    renderAt("/tags/new");
    await screen.findByRole("heading", { level: 1, name: texts.tagNew });

    const css = cssOf(input(labels.name).closest("form")!);
    expect(css).toContain("flex-direction: column");
    expect(css).toContain("max-width: 640px");
    expect(css).toContain("gap: var(--spacingVerticalM)");
  });

  it("FDS-UI-06.1, SDS-UI-119 shows Save as primary submit and Cancel left-aligned at the bottom of the form", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device]) });
    renderAt("/tags/new");
    await screen.findByRole("heading", { level: 1, name: texts.tagNew });

    const saveButton = screen.getByRole("button", { name: texts.save }) as HTMLButtonElement;
    const cancelButton = screen.getByRole("button", { name: texts.cancel });
    const row = saveButton.parentElement!;
    expect(row.parentElement?.tagName).toBe("FORM");
    expect(row.parentElement?.lastElementChild).toBe(row);
    expect(Array.from(row.children)).toEqual([saveButton, cancelButton]);
    expect(saveButton.type).toBe("submit");
    expect(cssOf(saveButton)).toContain("var(--colorBrandBackground)");
    expect(cssOf(row)).toContain("justify-content: flex-start");
  });

  it("FDS-UI-06.2, FDS-UI-10.6, SDS-UI-120 sends an unreadable number input as null", async () => {
    const calls = stubRoutes({
      "GET /api/devices": () => json(200, [device]),
      [`POST /api/devices/${deviceId}/tags`]: () => json(422, { errors: { scanRate: ["The item is required."] } }),
    });
    renderAt("/tags/new");
    await selectDevice(device.name);

    type(labels.scanRate, "fast");
    type(labels.deadband, "");
    save();

    await screen.findByText(texts.configurationError(texts.tagItems.scanRate, "The item is required."));
    expect(calls.find((call) => call.method === "POST")?.body).toMatchObject({ scanRate: null, deadband: null });
  });

  it("FDS-UI-14.2, SDS-UI-157 fills device, name, address, and data type from the TagPrefill router state", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device, otherDevice]) });
    const prefill: TagPrefill = { deviceId: otherDevice.id, name: "Press 2.IMM.ActualCycleTime", address: "imm=IMM/x#Y", dataType: 6 };

    renderAt("/tags/new", prefill);

    await screen.findByRole("heading", { level: 1, name: texts.tagNew });
    await waitFor(() => expect(deviceSelector().textContent).toBe("Press 2"));
    expect(input(labels.name).value).toBe("Press 2.IMM.ActualCycleTime");
    expect(input(labels.address).value).toBe("imm=IMM/x#Y");
    expect(dropdown(labels.dataType).textContent).toBe("Double");
    expect(input(labels.description).value).toBe("");
    expect(dropdown(labels.tagType).textContent).toBe("");
  });

  it("FDS-UI-14.2, FDS-UI-14.4, SDS-UI-157 leaves the data type unfilled when the TagPrefill has none", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device]) });
    const prefill: TagPrefill = { deviceId, name: "Press 1.IMM.Stamp", address: "imm=IMM/x#Stamp", dataType: undefined };

    renderAt("/tags/new", prefill);

    await screen.findByRole("heading", { level: 1, name: texts.tagNew });
    expect(input(labels.name).value).toBe("Press 1.IMM.Stamp");
    expect(dropdown(labels.dataType).textContent).toBe("");
  });

  it("FDS-UI-14.5, SDS-UI-160 shows the browse path syntax as help of the address", async () => {
    stubRoutes({ "GET /api/devices": () => json(200, [device]) });
    renderAt("/tags/new");
    await screen.findByRole("heading", { level: 1, name: texts.tagNew });

    expect(screen.queryByText(texts.tagAddressHelp)).toBeNull();
    fireEvent.click(screen.getByLabelText(labels.address, { selector: "button" }));

    const help = await screen.findByText(texts.tagAddressHelp);
    expect(help.textContent).toContain("imm=<interface name>/<namespace URI>#<BrowseName>/");
    expect(screen.queryAllByLabelText(labels.name, { selector: "button" })).toEqual([]);
  });
});
