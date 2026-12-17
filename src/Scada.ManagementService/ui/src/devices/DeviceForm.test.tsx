import { cleanup, fireEvent, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, stubRoutes } from "../api/fetchDouble";
import { device, deviceId } from "../api/testData";
import { texts } from "../texts";
import { renderAt } from "../testRender";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const { id: _id, ...stored } = device;
const labels = texts.deviceItems;
const input = (label: string) => screen.getByLabelText(label) as HTMLInputElement;
const type = (label: string, value: string) => fireEvent.change(input(label), { target: { value } });
const save = () => fireEvent.click(screen.getByRole("button", { name: texts.save }));

/** Fills every input of the new device form with the items of the test device. */
function fillNewForm() {
  type(labels.name, device.name);
  type(labels.description, device.description);
  type(labels.deviceType, String(device.deviceType));
  fireEvent.click(input(labels.isEnabled));
  type(labels.reconnectPeriod, String(device.reconnectPeriod));
  type(labels.authentication, String(device.authentication));
  type(labels.settings, device.settings);
}

const errors422 = {
  title: "One or more validation errors occurred.",
  status: 422,
  errors: { name: ["Another device has this name."], settings: ["The item is required.", "Second message."] },
};

describe("DeviceForm", () => {
  it("FDS-UI-03.1, FDS-UI-08.1, SDS-UI-19 offers a field for every device item and a checkbox for the enabled flag", async () => {
    stubRoutes({});

    renderAt("/devices/new");

    await screen.findByRole("heading", { name: texts.deviceNew });
    for (const label of Object.values(labels)) {
      expect(screen.getByLabelText(label)).toBeTruthy();
    }
    expect(input(labels.isEnabled).type).toBe("checkbox");
  });

  it("FDS-UI-03.2, SDS-UI-20 posts the new device and shows the stored device of the 201 response", async () => {
    const calls = stubRoutes({ "POST /api/devices": () => json(201, { ...device, description: "As stored" }) });
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

    fillNewForm();
    save();

    expect(await screen.findByRole("heading", { name: texts.deviceDetails })).toBeTruthy();
    expect(await screen.findByText("As stored")).toBeTruthy();
    expect(calls).toHaveLength(1);
    expect(calls[0]).toMatchObject({ method: "POST", url: "/api/devices" });
    expect(calls[0].body).toEqual(stored);
  });

  it("FDS-UI-03.3, SDS-UI-21 fills every input of the edit form from the stored device", async () => {
    stubRoutes({ [`GET /api/devices/${deviceId}`]: () => json(200, device) });

    renderAt(`/devices/${deviceId}/edit`);

    await waitFor(() => expect(input(labels.name).value).toBe("Press 1"));
    expect(input(labels.description).value).toBe("Injection press");
    expect(input(labels.deviceType).value).toBe("1");
    expect(input(labels.isEnabled).checked).toBe(true);
    expect(input(labels.reconnectPeriod).value).toBe("5000");
    expect(input(labels.authentication).value).toBe("0");
    expect(input(labels.credentialId).value).toBe("");
    expect(input(labels.settings).value).toBe(device.settings);
  });

  it("FDS-UI-03.4, SDS-UI-22 puts the changed device and shows the stored device of the response", async () => {
    const calls = stubRoutes({
      [`GET /api/devices/${deviceId}`]: () => json(200, device),
      [`PUT /api/devices/${deviceId}`]: () => json(200, { ...device, name: "Press 1A" }),
    });
    renderAt(`/devices/${deviceId}/edit`);
    await waitFor(() => expect(input(labels.name).value).toBe("Press 1"));

    type(labels.name, "Press 1A");
    save();

    expect(await screen.findByRole("heading", { name: texts.deviceDetails })).toBeTruthy();
    expect(await screen.findByText("Press 1A")).toBeTruthy();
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

    await screen.findByRole("heading", { name: texts.deviceDetails });
    expect(calls[1].body).toEqual({ ...stored, isEnabled: false });
  });

  it("FDS-UI-10.1, SDS-UI-41 lists every reported configuration error above the form", async () => {
    stubRoutes({ "POST /api/devices": () => json(422, errors422) });
    renderAt("/devices/new");
    await screen.findByRole("heading", { name: texts.deviceNew });

    save();

    expect(await screen.findByText(texts.configurationError("name", "Another device has this name."))).toBeTruthy();
    expect(screen.getByText(texts.configurationError("settings", "The item is required."))).toBeTruthy();
    expect(screen.getByText(texts.configurationError("settings", "Second message."))).toBeTruthy();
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

    await screen.findByText(texts.configurationError("name", "The item is required."));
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

    await screen.findByText(texts.configurationError("settings", "The item must be a JSON string."));
    expect(screen.queryByText(texts.configurationError("name", "The item is required."))).toBeNull();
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
});
