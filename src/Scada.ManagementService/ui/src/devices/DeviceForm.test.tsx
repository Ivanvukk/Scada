import { cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { defaultSettings, defaultSettingsText } from "../api/defaultSettings";
import { json, stubRoutes, type FetchCall } from "@scada/ui-shared/fetchDouble";
import { device, deviceId } from "../api/testData";
import { texts } from "../texts";
import { cssOf } from "@scada/ui-shared/testCss";
import { renderAt } from "../testRender";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const { id: _id, ...stored } = device;
const labels = texts.deviceItems;
const opcUaLabels = texts.settingsItems;
const endpointUrl = "opc.tcp://press-1:4840";
/** Default OPC UA settings with the endpoint URL set, as the form writes them. */
const defaultsWithEndpoint = (url: string) => JSON.stringify({ ...defaultSettings[1], endpointUrl: url }, null, 2);
const input = (label: string) => screen.getByLabelText(label) as HTMLInputElement;
/** The input of an OPC UA settings item; its help button carries the label as well. */
const setting = (label: string) => screen.getByLabelText(label, { selector: "input" }) as HTMLInputElement;
const type = (label: string, value: string) => fireEvent.change(input(label), { target: { value } });
const save = () => fireEvent.click(screen.getByRole("button", { name: texts.save }));
/** The Machine description load of the detail page, which the device calls below leave out. */
const machineDescription = `GET /api/devices/${deviceId}/machine-description`;
const withoutMachineDescription = (calls: FetchCall[]) =>
  calls.filter((call) => `${call.method} ${call.url}` !== machineDescription);

/** Opens the device type picker from the form and selects the card of the type name. */
async function pickType(buttonName: string, typeName: string) {
  fireEvent.click(screen.getByRole("button", { name: buttonName }));
  const dialog = await screen.findByRole("dialog");
  fireEvent.click(within(dialog).getByText(typeName));
  await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
}

/** Selects the option of the name in the Dropdown of the label. */
async function select(label: string, name: string) {
  fireEvent.click(screen.getByRole("combobox", { name: label }));
  fireEvent.click(await screen.findByRole("option", { name }));
}

/** Fills every input of the new device form with the items of the test device. */
async function fillNewForm() {
  type(labels.name, device.name);
  type(labels.description, device.description);
  await pickType(texts.choose, "OpcUa");
  fireEvent.click(input(labels.isEnabled));
  type(labels.reconnectPeriod, String(device.reconnectPeriod));
  await select(labels.authentication, "None");
  fireEvent.change(setting(opcUaLabels.endpointUrl), { target: { value: endpointUrl } });
}

const errors422 = {
  title: "One or more validation errors occurred.",
  status: 422,
  errors: { name: ["Another device has this name."], settings: ["The item is required.", "Second message."] },
};

describe("DeviceForm", () => {
  it("FDS-UI-03.1, FDS-UI-08.1, SDS-UI-19, SDS-UI-80 offers a field for every device item and a switch for the enabled flag", async () => {
    stubRoutes({});

    renderAt("/devices/new");

    await screen.findByRole("heading", { name: texts.deviceNew });
    for (const label of Object.values(labels)) {
      expect(screen.getByLabelText(label)).toBeTruthy();
    }
    expect(input(labels.isEnabled).type).toBe("checkbox");
    expect(input(labels.isEnabled).getAttribute("role")).toBe("switch");
    expect(input(labels.isEnabled).closest(".fui-Field")).not.toBeNull();
  });

  it("FDS-UI-03.2, SDS-UI-20 posts the new device and shows the stored device of the 201 response", async () => {
    const all = stubRoutes({
      "POST /api/devices": () => json(201, { ...device, description: "As stored" }),
      [machineDescription]: () => json(404, {}),
    });
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

    await fillNewForm();
    save();

    expect(await screen.findByRole("heading", { level: 1, name: device.name })).toBeTruthy();
    expect(await screen.findByText("As stored")).toBeTruthy();
    const calls = withoutMachineDescription(all);
    expect(calls).toHaveLength(1);
    expect(calls[0]).toMatchObject({ method: "POST", url: "/api/devices" });
    expect(calls[0].body).toEqual({ ...stored, settings: defaultsWithEndpoint(endpointUrl) });
  });

  it("FDS-UI-03.3, SDS-UI-21 fills every control of the edit form from the stored device", async () => {
    stubRoutes({ [`GET /api/devices/${deviceId}`]: () => json(200, device) });

    renderAt(`/devices/${deviceId}/edit`);

    await waitFor(() => expect(input(labels.name).value).toBe("Press 1"));
    expect(input(labels.description).value).toBe("Injection press");
    expect(input(labels.deviceType).textContent).toContain("OpcUa");
    expect(input(labels.isEnabled).checked).toBe(true);
    expect(input(labels.reconnectPeriod).value).toBe("5000");
    expect(screen.getByRole("combobox", { name: labels.authentication }).textContent).toBe("None");
    expect(input(labels.credentialId).value).toBe("");
    expect(setting(opcUaLabels.endpointUrl).value).toBe(endpointUrl);
  });

  it("FDS-UI-03.4, SDS-UI-22 puts the changed device and shows the stored device of the response", async () => {
    const all = stubRoutes({
      [`GET /api/devices/${deviceId}`]: () => json(200, device),
      [`PUT /api/devices/${deviceId}`]: () => json(200, { ...device, name: "Press 1A" }),
      [machineDescription]: () => json(404, {}),
    });
    renderAt(`/devices/${deviceId}/edit`);
    await waitFor(() => expect(input(labels.name).value).toBe("Press 1"));

    type(labels.name, "Press 1A");
    save();

    expect(await screen.findByRole("heading", { level: 1, name: "Press 1A" })).toBeTruthy();
    expect(screen.getAllByText("Press 1A")).toHaveLength(2);
    const calls = withoutMachineDescription(all);
    expect(calls.map((call) => call.method)).toEqual(["GET", "PUT"]);
    expect(calls[1]).toMatchObject({ url: `/api/devices/${deviceId}`, body: { ...stored, name: "Press 1A" } });
  });

  it("FDS-UI-08.2, SDS-UI-23 sends every stored item unchanged when only the enabled flag changes", async () => {
    const calls = stubRoutes({
      [`GET /api/devices/${deviceId}`]: () => json(200, device),
      [`PUT /api/devices/${deviceId}`]: () => json(200, { ...device, isEnabled: false }),
    });
    renderAt(`/devices/${deviceId}/edit`);
    await waitFor(() => expect(input(labels.isEnabled).checked).toBe(true));

    fireEvent.click(input(labels.isEnabled));
    save();

    await screen.findByRole("heading", { level: 1, name: device.name });
    expect(calls[1].body).toEqual({ ...stored, isEnabled: false });
  });

  it("FDS-UI-10.1, SDS-UI-41 lists every reported configuration error above the form", async () => {
    stubRoutes({ "POST /api/devices": () => json(422, errors422) });
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

    save();

    expect(await screen.findByText(texts.configurationError(texts.deviceItems.name, "Another device has this name."))).toBeTruthy();
    expect(screen.getByText(texts.configurationError(texts.deviceItems.settings, "The item is required."))).toBeTruthy();
    expect(screen.getByText(texts.configurationError(texts.deviceItems.settings, "Second message."))).toBeTruthy();
  });

  it("FDS-UI-10.2, SDS-UI-42 shows each reported error at the field of the item it names", async () => {
    stubRoutes({ "POST /api/devices": () => json(422, errors422) });
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

    save();

    await screen.findByText("Another device has this name.");
    expect(input(labels.name).getAttribute("aria-invalid")).toBe("true");
    expect(input(labels.settings).getAttribute("aria-invalid")).toBe("true");
    expect(input(labels.description).getAttribute("aria-invalid")).not.toBe("true");
    const describedBy = (label: string) =>
      (input(label).getAttribute("aria-describedby") ?? "")
        .split(" ")
        .map((id) => document.getElementById(id)?.textContent)
        .join(" ");
    expect(describedBy(labels.name)).toContain("Another device has this name.");
    expect(describedBy(labels.settings)).toContain("The item is required. Second message.");
  });

  it("FDS-UI-10.3, SDS-UI-43 shows that the request is invalid on an invalid result", async () => {
    stubRoutes({ "POST /api/devices": () => json(400, {}) });
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

    save();

    expect(await screen.findByText(texts.requestInvalid)).toBeTruthy();
  });

  const rejections: [status: number, body: unknown, shown: string][] = [
    [422, errors422, "Another device has this name."],
    [400, {}, texts.requestInvalid],
  ];
  for (const [status, body, shown] of rejections) {
    it(`FDS-UI-10.5, SDS-UI-44 keeps the entered values after status ${status}`, async () => {
      stubRoutes({
        [`GET /api/devices/${deviceId}`]: () => json(200, device),
        [`PUT /api/devices/${deviceId}`]: () => json(status, body),
      });
      renderAt(`/devices/${deviceId}/edit`);
      await waitFor(() => expect(input(labels.name).value).toBe("Press 1"));

      type(labels.name, "Press 2");
      type(labels.reconnectPeriod, "7000");
      fireEvent.click(input(labels.isEnabled));
      save();

      await screen.findByText(shown);
      expect(input(labels.name).value).toBe("Press 2");
      expect(input(labels.reconnectPeriod).value).toBe("7000");
      expect(input(labels.isEnabled).checked).toBe(false);
      expect(screen.getByRole("heading", { level: 1 }).textContent).toBe(texts.deviceEdit);
    });
  }

  it("FDS-UI-10.6, SDS-UI-45 sends an empty form without own checks and shows only the reported errors", async () => {
    let response = () => json(422, { errors: { name: ["The item is required."] } });
    const calls = stubRoutes({ "POST /api/devices": () => response() });
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

    save();

    await screen.findByText(texts.configurationError(texts.deviceItems.name, "The item is required."));
    expect(calls).toHaveLength(1);
    expect(calls[0].body).toEqual({
      name: "",
      description: "",
      deviceType: null,
      isEnabled: false,
      reconnectPeriod: null,
      authentication: null,
      credentialId: null,
      settings: "",
    });
    expect(document.querySelectorAll('[aria-invalid="true"]')).toHaveLength(1);

    response = () => json(422, { errors: { settings: ["The item must be a JSON string."] } });
    save();

    await screen.findByText(texts.configurationError(texts.deviceItems.settings, "The item must be a JSON string."));
    expect(screen.queryByText(texts.configurationError(texts.deviceItems.name, "The item is required."))).toBeNull();
    expect(input(labels.name).getAttribute("aria-invalid")).not.toBe("true");
  });

  it("FDS-UI-11.1, SDS-UI-46 shows that the configuration cannot be reached when the save gets no response", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.reject(new TypeError("Failed to fetch"))));
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

    save();

    expect(await screen.findByText(texts.configurationUnreachable)).toBeTruthy();
  });

  it("FDS-UI-11.2, SDS-UI-57 shows an error toast that the request failed when the save gets a server error", async () => {
    stubRoutes({ "POST /api/devices": () => json(500, {}) });
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

    save();

    expect(await screen.findByText(texts.requestFailed)).toBeTruthy();
  });
  it("FDS-UI-03.1, SDS-UI-70 shows the title New device or Edit device without header actions", async () => {
    stubRoutes({ [`GET /api/devices/${deviceId}`]: () => json(200, device) });
    renderAt("/devices/new");

    const heading = await screen.findByRole("heading", { level: 1, name: texts.deviceNew });
    expect(within(heading.parentElement!).queryAllByRole("button")).toEqual([]);
    cleanup();

    renderAt(`/devices/${deviceId}/edit`);
    const editHeading = await screen.findByRole("heading", { level: 1, name: texts.deviceEdit });
    expect(within(editHeading.parentElement!).queryAllByRole("button")).toEqual([]);
  });

  it("FDS-UI-03.1, SDS-UI-77 shows the type of the query as text and Change picks another type", async () => {
    const calls = stubRoutes({ "POST /api/devices": () => json(422, { errors: { name: ["The item is required."] } }) });
    renderAt("/devices/new?type=0");
    await screen.findByRole("heading", { name: texts.deviceNew });

    expect(input(labels.deviceType).textContent).toContain("Simulator");
    await pickType(texts.change, "Modbus");
    expect(input(labels.deviceType).textContent).toContain("Modbus");
    save();

    await screen.findByText(texts.configurationError(texts.deviceItems.name, "The item is required."));
    expect(calls[0].body).toMatchObject({ deviceType: 2 });
  });

  it("FDS-UI-03.3, SDS-UI-77 shows the stored type with Change on edit and puts the changed type", async () => {
    const calls = stubRoutes({
      [`GET /api/devices/${deviceId}`]: () => json(200, device),
      [`PUT /api/devices/${deviceId}`]: () => json(200, { ...device, deviceType: 0 }),
    });
    renderAt(`/devices/${deviceId}/edit`);
    await waitFor(() => expect(input(labels.deviceType).textContent).toContain("OpcUa"));

    await pickType(texts.change, "Simulator");
    save();

    await screen.findByRole("heading", { level: 1, name: device.name });
    expect(calls[1].body).toEqual({ ...stored, deviceType: 0 });
  });

  it("FDS-UI-03.1, SDS-UI-75 Cancel in the picker of the form keeps the chosen type", async () => {
    stubRoutes({});
    renderAt("/devices/new?type=1");
    await screen.findByRole("heading", { name: texts.deviceNew });

    fireEvent.click(screen.getByRole("button", { name: texts.change }));
    fireEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: texts.cancel }));

    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(input(labels.deviceType).textContent).toContain("OpcUa");
  });

  for (const path of ["/devices/new", "/devices/new?type=9", "/devices/new?type=x", "/devices/new?type="]) {
    it(`FDS-UI-03.1, FDS-UI-10.6, SDS-UI-78 ${path} shows that no type is chosen and still sends the form`, async () => {
      const calls = stubRoutes({ "POST /api/devices": () => json(422, { errors: { deviceType: ["The item is required."] } }) });
      renderAt(path);
      await screen.findByRole("heading", { name: texts.deviceNew });

      expect(input(labels.deviceType).textContent).toContain(texts.noDeviceTypeChosen);
      expect(screen.getByRole("button", { name: texts.choose })).toBeTruthy();
      save();

      await screen.findByText(texts.configurationError(texts.deviceItems.deviceType, "The item is required."));
      expect(calls).toHaveLength(1);
      expect(calls[0].body).toMatchObject({ deviceType: null });
      expect(input(labels.deviceType).getAttribute("aria-invalid")).toBe("true");
    });
  }

  it("FDS-UI-03.1, SDS-UI-79 lays out one column of at most 640 px with Input for name, description, and credential ID", async () => {
    stubRoutes({});
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

    const css = cssOf(input(labels.name).closest("form")!);
    expect(css).toContain("flex-direction: column");
    expect(css).toContain("max-width: 640px");
    expect(css).toContain("gap: var(--spacingVerticalM)");
    for (const label of [labels.name, labels.description, labels.credentialId]) {
      expect(input(label).tagName).toBe("INPUT");
      expect(input(label).type).toBe("text");
      expect(input(label).closest(".fui-Input")).not.toBeNull();
    }
  });

  it("FDS-UI-03.1, SDS-UI-81 offers the reconnect period as a number input labelled with ms", async () => {
    stubRoutes({});
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

    expect(texts.deviceItems.reconnectPeriod).toBe("Reconnect period (ms)");
    expect(input(labels.reconnectPeriod).type).toBe("number");
  });

  it("FDS-UI-03.1, SDS-UI-82 offers authentication as a Dropdown of names and sends the number", async () => {
    const calls = stubRoutes({ "POST /api/devices": () => json(422, { errors: { name: ["The item is required."] } }) });
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

    fireEvent.click(screen.getByRole("combobox", { name: labels.authentication }));
    expect((await screen.findAllByRole("option")).map((option) => option.textContent)).toEqual([
      "None",
      "UserName",
      "Certificate",
    ]);
    fireEvent.click(screen.getByRole("option", { name: "Certificate" }));
    expect(screen.getByRole("combobox", { name: labels.authentication }).textContent).toBe("Certificate");
    save();

    await screen.findByText(texts.configurationError(texts.deviceItems.name, "The item is required."));
    expect(calls[0].body).toMatchObject({ authentication: 2 });
  });

  it("FDS-UI-03.1, SDS-UI-84 offers the settings as a monospace Textarea of 8 rows with vertical resize", async () => {
    stubRoutes({});
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

    const settings = input(labels.settings) as unknown as HTMLTextAreaElement;
    expect(settings.tagName).toBe("TEXTAREA");
    expect(settings.rows).toBe(8);
    expect(cssOf(settings)).toContain("font-family: var(--fontFamilyMonospace)");
    expect(cssOf(settings)).toContain("resize: vertical");
  });

  it("FDS-UI-03.1, SDS-UI-85 shows Save as primary submit and Cancel left-aligned at the bottom of the form", async () => {
    stubRoutes({});
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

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

  it("FDS-UI-03.1, FDS-UI-03.5, SDS-UI-86 Cancel on a new device goes to the list and sends nothing", async () => {
    const calls = stubRoutes({ "GET /api/devices": () => json(200, []) });
    const router = renderAt("/devices/new?type=1");
    await screen.findByRole("heading", { name: texts.deviceNew });
    type(labels.name, "Press 9");

    fireEvent.click(screen.getByRole("button", { name: texts.cancel }));

    expect(await screen.findByRole("heading", { level: 1, name: texts.deviceList })).toBeTruthy();
    expect(router.state.location.pathname).toBe("/devices");
    expect(calls.filter((call) => call.method !== "GET")).toEqual([]);
  });

  it("FDS-UI-03.3, FDS-UI-03.5, SDS-UI-86 Cancel on edit goes to the device and sends nothing", async () => {
    const calls = stubRoutes({ [`GET /api/devices/${deviceId}`]: () => json(200, device) });
    const router = renderAt(`/devices/${deviceId}/edit`);
    await waitFor(() => expect(input(labels.name).value).toBe("Press 1"));
    type(labels.name, "Press 9");

    fireEvent.click(screen.getByRole("button", { name: texts.cancel }));

    expect(await screen.findByRole("heading", { level: 1, name: device.name })).toBeTruthy();
    expect(router.state.location.pathname).toBe(`/devices/${deviceId}`);
    expect(calls.filter((call) => call.method !== "GET")).toEqual([]);
  });
  it("FDS-UI-03.6, SDS-UI-94, SDS-UI-98 fills the settings with the defaults of the type from the query", async () => {
    const calls = stubRoutes({ "POST /api/devices": () => json(422, { errors: { name: ["The item is required."] } }) });
    renderAt("/devices/new?type=1");
    await screen.findByRole("heading", { name: texts.deviceNew });

    expect(screen.getByRole("combobox", { name: opcUaLabels.securityMode }).textContent).toBe("SignAndEncrypt");
    expect(setting(opcUaLabels.publishingInterval).value).toBe("500");
    save();

    await screen.findByText(texts.configurationError(texts.deviceItems.name, "The item is required."));
    expect(calls[0].body).toMatchObject({ settings: defaultSettingsText(1) });
  });

  it("FDS-UI-03.6, SDS-UI-94 replaces the defaults when the type changes before the settings are edited", async () => {
    const calls = stubRoutes({ "POST /api/devices": () => json(422, { errors: { name: ["The item is required."] } }) });
    renderAt("/devices/new?type=1");
    await screen.findByRole("heading", { name: texts.deviceNew });

    await pickType(texts.change, "Modbus");
    expect(input(labels.settings).value).toBe(defaultSettingsText(2));
    await pickType(texts.change, "OpcUa");
    expect(screen.getByRole("combobox", { name: opcUaLabels.securityMode }).textContent).toBe("SignAndEncrypt");
    save();

    await screen.findByText(texts.configurationError(texts.deviceItems.name, "The item is required."));
    expect(calls[0].body).toMatchObject({ deviceType: 1, settings: defaultSettingsText(1) });
  });

  it("FDS-UI-03.6, SDS-UI-94 fills the defaults when the type is chosen on a new device without a type", async () => {
    stubRoutes({});
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

    expect(input(labels.settings).value).toBe("");
    await pickType(texts.choose, "OpcUa");
    expect(setting(opcUaLabels.sessionTimeout).value).toBe("60000");
    await pickType(texts.change, "Modbus");
    expect(input(labels.settings).value).toBe(defaultSettingsText(2));
  });

  it("FDS-UI-03.6, SDS-UI-94 keeps the edited settings when the type changes", async () => {
    stubRoutes({});
    renderAt("/devices/new?type=1");
    await screen.findByRole("heading", { name: texts.deviceNew });

    fireEvent.change(setting(opcUaLabels.endpointUrl), { target: { value: "opc.tcp://edited:4840" } });
    await pickType(texts.change, "Simulator");

    expect(input(labels.deviceType).textContent).toContain("Simulator");
    expect(input(labels.settings).value).toBe(defaultsWithEndpoint("opc.tcp://edited:4840"));
  });

  it("FDS-UI-03.3, FDS-UI-03.6, SDS-UI-94 shows the stored settings unchanged on edit, also after a type change", async () => {
    stubRoutes({ [`GET /api/devices/${deviceId}`]: () => json(200, device) });
    renderAt(`/devices/${deviceId}/edit`);
    await waitFor(() => expect(setting(opcUaLabels.endpointUrl).value).toBe(endpointUrl));

    await pickType(texts.change, "Modbus");

    expect(input(labels.deviceType).textContent).toContain("Modbus");
    expect(input(labels.settings).value).toBe(device.settings);
  });
});
