import { cleanup, fireEvent, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { defaultSettings } from "../api/defaultSettings";
import { json, stubRoutes } from "@scada/ui-shared/fetchDouble";
import { device, deviceId } from "../api/testData";
import { texts } from "../texts";
import { renderAt } from "../testRender";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const labels = texts.settingsItems;
const endpointUrl = "opc.tcp://press-1:4840";
/** The control of a settings item; its help button carries the label as well. */
const control = (label: string) => screen.getByLabelText(label, { selector: "input" }) as HTMLInputElement;
const combobox = (label: string) => screen.getByRole("combobox", { name: label });
const type = (label: string, value: string) => fireEvent.change(control(label), { target: { value } });
/** The help button of a settings item, next to its label. */
const helpButton = (label: string) => screen.getByLabelText(label, { selector: "button:not([role=combobox])" });
const save = () => fireEvent.click(screen.getByRole("button", { name: texts.save }));
const indented = (settings: object) => JSON.stringify(settings, null, 2);

/** Selects the option of the name in the Dropdown of the label. */
async function select(label: string, name: string) {
  fireEvent.click(combobox(label));
  fireEvent.click(await screen.findByRole("option", { name }));
  await waitFor(() => expect(screen.queryByRole("listbox")).toBeNull());
}

/** Names of the options of the Dropdown of the label, then closes it. */
async function optionsOf(label: string) {
  fireEvent.click(combobox(label));
  const names = (await screen.findAllByRole("option")).map((option) => option.textContent);
  fireEvent.click(combobox(label));
  await waitFor(() => expect(screen.queryByRole("listbox")).toBeNull());
  return names;
}

/** Opens the edit form of the test device with the stored settings text, answering PUT with 200. */
async function editWith(settings: string) {
  const calls = stubRoutes({
    [`GET /api/devices/${deviceId}`]: () => json(200, { ...device, settings }),
    [`PUT /api/devices/${deviceId}`]: () => json(200, device),
  });
  renderAt(`/devices/${deviceId}/edit`);
  await screen.findByRole("heading", { name: texts.deviceEdit });
  await waitFor(() => expect(screen.getByLabelText(texts.deviceItems.name)).toBeTruthy());
  return calls;
}

/** Saves the form and returns the sent settings text. */
async function savedSettings(calls: { method: string; body?: unknown }[]) {
  save();
  await screen.findByRole("heading", { level: 1, name: device.name });
  return (calls.find((call) => call.method !== "GET")?.body as { settings: string }).settings;
}

/** Opens the new device form for OpcUa, answering POST with 201. */
async function newOpcUa() {
  const calls = stubRoutes({ "POST /api/devices": () => json(201, device) });
  renderAt("/devices/new?type=1");
  await screen.findByRole("heading", { name: texts.deviceNew });
  return calls;
}

describe("OpcUaSettingsForm", () => {
  it("FDS-UI-03.7, SDS-UI-95, SDS-UI-96 replaces the settings Textarea with the controls of the guide, in that order", async () => {
    await newOpcUa();

    expect(document.querySelector("textarea")).toBeNull();
    const group = screen.getByRole("group", { name: texts.deviceItems.settings });
    expect(Array.from(group.querySelectorAll("label"), (label) => label.textContent)).toEqual(Object.values(labels));
    expect(control(labels.endpointUrl).type).toBe("text");
    for (const label of [labels.publishingInterval, labels.sessionTimeout, labels.silenceLimit, labels.queueSize]) {
      expect(control(label).type).toBe("number");
    }
    expect(labels.publishingInterval.endsWith("(ms)")).toBe(true);
    expect(labels.sessionTimeout.endsWith("(ms)")).toBe(true);
    expect(labels.silenceLimit.endsWith("(ms)")).toBe(true);
    expect(control(labels.autoAcceptUntrustedCertificates).getAttribute("role")).toBe("switch");
    expect(await optionsOf(labels.securityMode)).toEqual(["None", "Sign", "SignAndEncrypt"]);
    expect(await optionsOf(labels.securityPolicy)).toEqual([texts.settingsNotSet, "Basic256"]);
    expect(await optionsOf(labels.interfaceProfile)).toEqual(["None", "Euromap77"]);
    expect(await optionsOf(labels.discardOldest)).toEqual([texts.settingsNotSet, texts.yes, texts.no]);
  });

  it("FDS-UI-03.7, SDS-UI-96, SDS-UI-102 sends every control's value as JSON indented by 2 spaces", async () => {
    const calls = await newOpcUa();

    type(labels.endpointUrl, endpointUrl);
    await select(labels.securityMode, "Sign");
    await select(labels.securityPolicy, "Basic256");
    await select(labels.interfaceProfile, "Euromap77");
    type(labels.publishingInterval, "250");
    type(labels.sessionTimeout, "30000");
    type(labels.silenceLimit, "1500");
    type(labels.queueSize, "10");
    fireEvent.click(control(labels.autoAcceptUntrustedCertificates));
    await select(labels.discardOldest, texts.no);

    expect(await savedSettings(calls)).toBe(
      indented({
        endpointUrl,
        securityMode: "Sign",
        publishingInterval: 250,
        sessionTimeout: 30000,
        autoAcceptUntrustedCertificates: true,
        silenceLimit: 1500,
        queueSize: 10,
        discardOldest: false,
        interfaceProfile: "Euromap77",
        reconnectOnFailedDiscovery: true,
        securityPolicy: "Basic256",
      }),
    );
  });

  it("FDS-UI-03.8, SDS-UI-97 opens the help of security mode on click with its allowed values", async () => {
    await newOpcUa();

    expect(screen.queryByText(texts.settingsHelp.securityMode)).toBeNull();
    fireEvent.click(helpButton(labels.securityMode));

    const help = await screen.findByText(texts.settingsHelp.securityMode);
    expect(help.textContent).toContain("None, Sign, SignAndEncrypt");
    expect(help.textContent).toContain("Default: SignAndEncrypt");
  });

  it("FDS-UI-03.8, SDS-UI-97 offers a help popup with values and default next to every settings item", async () => {
    await newOpcUa();

    for (const item of Object.keys(labels) as (keyof typeof labels)[]) {
      expect(texts.settingsHelp[item]).toContain("Values:");
      expect(texts.settingsHelp[item]).toContain("Default:");
      fireEvent.click(helpButton(labels[item]));
      expect(await screen.findByText(texts.settingsHelp[item])).toBeTruthy();
    }
    expect(texts.settingsHelp.silenceLimit).toContain("greater than 2 × publishing interval");
    expect(texts.settingsHelp.publishingInterval).toContain("Unit: ms");
  });

  it("FDS-UI-03.6, FDS-UI-03.7, SDS-UI-98 starts a new OpcUa device at the default settings", async () => {
    const calls = await newOpcUa();

    expect(control(labels.endpointUrl).value).toBe("");
    expect(combobox(labels.securityMode).textContent).toBe("SignAndEncrypt");
    expect(combobox(labels.securityPolicy).textContent).toBe(texts.settingsNotSet);
    expect(combobox(labels.interfaceProfile).textContent).toBe("None");
    expect(control(labels.publishingInterval).value).toBe("500");
    expect(control(labels.sessionTimeout).value).toBe("60000");
    expect(control(labels.silenceLimit).value).toBe("2000");
    expect(control(labels.queueSize).value).toBe("");
    expect(control(labels.autoAcceptUntrustedCertificates).checked).toBe(false);
    expect(combobox(labels.discardOldest).textContent).toBe(texts.settingsNotSet);
    type(labels.endpointUrl, endpointUrl);

    expect(await savedSettings(calls)).toBe(indented({ ...defaultSettings[1], endpointUrl }));
  });

  it("FDS-UI-03.9, SDS-UI-99 shows missing items as Default (<value>) on edit", async () => {
    await editWith(JSON.stringify({ endpointUrl, publishingInterval: 1000 }));

    await waitFor(() => expect(control(labels.endpointUrl).value).toBe(endpointUrl));
    expect(control(labels.publishingInterval).value).toBe("1000");
    expect(control(labels.sessionTimeout).value).toBe("");
    expect(control(labels.sessionTimeout).placeholder).toBe(texts.settingsDefault("60000"));
    expect(control(labels.silenceLimit).placeholder).toBe(texts.settingsDefault("2000"));
    expect(control(labels.queueSize).placeholder).toBe(texts.settingsDefault(texts.settingsNotSet));
    expect(combobox(labels.securityMode).textContent).toBe(texts.settingsDefault("SignAndEncrypt"));
    expect(combobox(labels.securityPolicy).textContent).toBe(texts.settingsDefault(texts.settingsNotSet));
    expect(combobox(labels.interfaceProfile).textContent).toBe(texts.settingsDefault("None"));
    expect(combobox(labels.discardOldest).textContent).toBe(texts.settingsDefault(texts.settingsNotSet));
    expect(screen.getByText(texts.settingsDefault(texts.switchOff))).toBeTruthy();
    expect(await optionsOf(labels.securityMode)).toEqual([
      texts.settingsDefault("SignAndEncrypt"),
      "None",
      "Sign",
      "SignAndEncrypt",
    ]);
  });

  it("FDS-UI-03.9, SDS-UI-99, SDS-UI-102 saves only the stored and the set items on edit", async () => {
    const calls = await editWith(JSON.stringify({ endpointUrl, publishingInterval: 1000, silenceLimit: 3000 }));
    await waitFor(() => expect(control(labels.endpointUrl).value).toBe(endpointUrl));

    type(labels.sessionTimeout, "30000");
    type(labels.silenceLimit, "");
    await select(labels.securityMode, "Sign");
    await select(labels.interfaceProfile, "Euromap77");
    await select(labels.interfaceProfile, texts.settingsDefault("None"));

    expect(await savedSettings(calls)).toBe(
      indented({ endpointUrl, publishingInterval: 1000, sessionTimeout: 30000, securityMode: "Sign" }),
    );
  });

  it("FDS-UI-03.10, SDS-UI-100 keeps stored properties that the form does not offer", async () => {
    const vendor = { mode: "fast", limits: [1, 2] };
    const calls = await editWith(JSON.stringify({ vendorOption: vendor, endpointUrl }));
    await waitFor(() => expect(control(labels.endpointUrl).value).toBe(endpointUrl));

    type(labels.endpointUrl, "opc.tcp://press-2:4840");

    expect(await savedSettings(calls)).toBe(indented({ vendorOption: vendor, endpointUrl: "opc.tcp://press-2:4840" }));
  });

  for (const storedText of ["not json", "[1, 2]", "42", ""]) {
    it(`FDS-UI-03.11, SDS-UI-101, SDS-UI-84 shows stored settings ${JSON.stringify(storedText)} as Textarea`, async () => {
      const calls = await editWith(storedText);
      const settings = (await screen.findByLabelText(texts.deviceItems.settings)) as HTMLTextAreaElement;

      expect(settings.tagName).toBe("TEXTAREA");
      expect(settings.value).toBe(storedText);
      expect(screen.queryByText(labels.endpointUrl)).toBeNull();
      fireEvent.change(settings, { target: { value: "{}" } });
      expect(screen.getByLabelText(texts.deviceItems.settings).tagName).toBe("TEXTAREA");

      expect(await savedSettings(calls)).toBe("{}");
    });
  }

  it("FDS-UI-03.1, SDS-UI-84, SDS-UI-95 keeps the Textarea for Simulator and Modbus", async () => {
    stubRoutes({});
    renderAt("/devices/new?type=0");
    await screen.findByRole("heading", { name: texts.deviceNew });

    expect(screen.getByLabelText(texts.deviceItems.settings).tagName).toBe("TEXTAREA");
    expect(screen.queryByText(labels.endpointUrl)).toBeNull();
    cleanup();

    stubRoutes({});
    renderAt("/devices/new?type=2");
    await screen.findByRole("heading", { name: texts.deviceNew });
    expect(screen.getByLabelText(texts.deviceItems.settings).tagName).toBe("TEXTAREA");
  });
  it("FDS-UI-16.1, SDS-UI-174, SDS-UI-175, SDS-UI-176 starts a new device with Reconnect on failed discovery on", async () => {
    await newOpcUa();

    const reconnect = control(labels.reconnectOnFailedDiscovery);
    expect(reconnect.getAttribute("role")).toBe("switch");
    expect(reconnect.checked).toBe(true);
    fireEvent.click(helpButton(labels.reconnectOnFailedDiscovery));
    expect(await screen.findByText(texts.settingsHelp.reconnectOnFailedDiscovery)).toBeTruthy();
  });

  it("FDS-UI-16.1, FDS-UI-03.9, SDS-UI-175, SDS-UI-99 shows a missing Reconnect on failed discovery checked and omits it on save", async () => {
    const calls = await editWith(JSON.stringify({ endpointUrl }));
    await waitFor(() => expect(control(labels.endpointUrl).value).toBe(endpointUrl));

    expect(control(labels.reconnectOnFailedDiscovery).checked).toBe(true);
    expect(screen.getByText(texts.settingsDefault(texts.switchOn))).toBeTruthy();

    expect(JSON.parse(await savedSettings(calls))).toEqual({ endpointUrl });
  });

  it("FDS-UI-16.1, SDS-UI-175 saves false when Reconnect on failed discovery is turned off", async () => {
    const calls = await editWith(JSON.stringify({ endpointUrl }));
    await waitFor(() => expect(control(labels.endpointUrl).value).toBe(endpointUrl));

    fireEvent.click(control(labels.reconnectOnFailedDiscovery));

    expect(control(labels.reconnectOnFailedDiscovery).checked).toBe(false);
    expect(await savedSettings(calls)).toBe(indented({ endpointUrl, reconnectOnFailedDiscovery: false }));
  });
});
