import { act, cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, stubFetch, stubRoutes, type FetchCall } from "@scada/ui-shared/fetchDouble";
import { device, deviceId } from "../api/testData";
import type { MachineDescriptionDto } from "../api/types";
import { texts } from "../texts";
import { renderAt } from "../testRender";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const deviceRoute = `GET /api/devices/${deviceId}`;
const descriptionRoute = `GET /api/devices/${deviceId}/machine-description`;
const euromap77 = { ...device, settings: JSON.stringify({ endpointUrl: "opc.tcp://press-1:4840", interfaceProfile: "Euromap77" }) };
const facet = "http://opcfoundation.org/UA-Profile/PlasticsRubber/IMM2MES/Server/Basic";

const description: MachineDescriptionDto = {
  reportTime: "2026-12-21T09:30:00Z",
  content: {
    deviceId,
    timestamp: "2026-12-21T09:30:00Z",
    profile: 1,
    facets: [facet],
    interfaces: [
      {
        name: "IMM_Acme_12345",
        identification: { manufacturer: "Acme", serialNumber: "12345", yearOfConstruction: 2024 },
        placeholders: { Moulds: ["Mould_1"], InjectionUnits: ["InjectionUnit_1", "InjectionUnit_2"] },
        nestedPlaceholders: { InjectionUnits: ["InjectionUnit_1/TemperatureZone_1"] },
        variables: [
          { component: "IMM_Acme_12345", name: "ActualCycleTime", address: "imm=IMM_Acme_12345/ns#ActualCycleTime", dataType: "Double" },
          {
            component: "InjectionUnit_1/TemperatureZone_1",
            name: "Temperature/Actual",
            address: "imm=IMM_Acme_12345/ns#InjectionUnit_1/TemperatureZone_1/Temperature/Actual",
            dataType: "Structure",
          },
          { component: "IMM_Acme_12345", name: "MachineMode", address: "imm=IMM_Acme_12345/ns#MachineMode", dataType: "Enumeration" },
        ],
      },
    ],
  },
};

const section = () => screen.getByRole("heading", { level: 2, name: texts.machineDescription }).closest("section")!;
/** Value next to the label in the section. */
const value = (label: string) => within(section()).getByText(label).closest("dt")!.nextElementSibling!.textContent;
/** Expands the branches of the path one after the other. */
async function expandPath(tree: HTMLElement, path: string[]) {
  for (const label of path) {
    fireEvent.click(await within(tree).findByRole("treeitem", { name: label }));
  }
}
const descriptionLoads = (calls: FetchCall[]) => calls.filter((call) => `${call.method} ${call.url}` === descriptionRoute);

/** Opens the detail page of the device with the Machine description answer. */
async function open(stored = device, answer: () => Response = () => json(200, description)) {
  const calls = stubRoutes({
    [deviceRoute]: () => json(200, stored),
    [descriptionRoute]: answer,
  });
  renderAt(`/devices/${deviceId}`);
  await screen.findByRole("heading", { level: 1, name: stored.name });
  return calls;
}

describe("MachineDescriptionSection", () => {
  it("FDS-UI-12.1, SDS-UI-143 shows the section below the device items for a device with a Machine description", async () => {
    await open();

    const heading = await screen.findByRole("heading", { level: 2, name: texts.machineDescription });
    const items = screen.getByText(texts.deviceItems.name).closest("dl")!;
    expect(items.compareDocumentPosition(heading) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it("FDS-UI-12.1, FDS-UI-12.6, SDS-UI-143, SDS-UI-148 shows No Machine description yet for a Euromap77 device without one", async () => {
    await open(euromap77, () => json(404, {}));

    await screen.findByRole("heading", { level: 2, name: texts.machineDescription });
    expect(within(section()).getByText("No Machine description yet")).toBeTruthy();
    expect(texts.noMachineDescription).toBe("No Machine description yet");
  });

  it("FDS-UI-12.1, SDS-UI-143 shows no section for a device without the Euromap77 profile and without a Machine description", async () => {
    const calls = await open(device, () => json(404, {}));

    await waitFor(() => expect(descriptionLoads(calls)).toHaveLength(1));
    expect(screen.queryByRole("heading", { level: 2, name: texts.machineDescription })).toBeNull();
    expect(screen.queryByText(texts.noMachineDescription)).toBeNull();
  });

  it("FDS-UI-12.2, SDS-UI-144 shows the report time in the local format", async () => {
    await open();

    await screen.findByRole("heading", { level: 2, name: texts.machineDescription });
    expect(value(texts.reportTime)).toBe(new Date("2026-12-21T09:30:00Z").toLocaleString());
  });

  it("FDS-UI-12.3, FDS-UI-12.7, SDS-UI-145 shows each Interface with its identification, labelled or by the reported name", async () => {
    await open();

    expect(await screen.findByRole("heading", { level: 3, name: "IMM_Acme_12345" })).toBeTruthy();
    expect(value(texts.identificationItems.manufacturer)).toBe("Acme");
    expect(value("Serial number")).toBe("12345");
    expect(value("yearOfConstruction")).toBe("2024");
    expect(within(section()).queryByText("serialNumber")).toBeNull();
  });

  it("FDS-UI-12.13, SDS-UI-165 shows every branch of the Interface tree collapsed", async () => {
    await open();

    const tree = await within(section()).findByRole("tree", { name: "IMM_Acme_12345" });
    const branches = within(tree).getAllByRole("treeitem").filter((item) => item.hasAttribute("aria-expanded"));
    expect(branches.map((item) => item.getAttribute("aria-expanded"))).toEqual(["false", "false", "false"]);
    expect(within(tree).queryByText("TemperatureZone_1")).toBeNull();
  });

  it("FDS-UI-12.4, FDS-UI-12.12, SDS-UI-163 shows a branch for each present instance, also without listed variables", async () => {
    await open();

    const tree = await within(section()).findByRole("tree", { name: "IMM_Acme_12345" });
    expect(within(tree).getByRole("treeitem", { name: "Mould_1" })).toBeTruthy();
    expect(within(tree).getByRole("treeitem", { name: "InjectionUnit_2" })).toBeTruthy();
    expect(within(tree).queryByRole("treeitem", { name: "Moulds" })).toBeNull();
  });

  it("FDS-UI-14.6, SDS-UI-172 shows an Interface without variables as an empty list", async () => {
    const { variables: _, ...withoutVariables } = description.content.interfaces[0];
    await open(device, () => json(200, { ...description, content: { ...description.content, interfaces: [withoutVariables] } }));

    const tree = await within(section()).findByRole("tree", { name: "IMM_Acme_12345" });
    expect(within(tree).getByRole("treeitem", { name: "Mould_1" })).toBeTruthy();
    expect(within(tree).queryByRole("button", { name: texts.createTag })).toBeNull();
  });

  it("FDS-UI-12.5, SDS-UI-147 lists each facet URI as text", async () => {
    await open();

    await screen.findByRole("heading", { level: 2, name: texts.machineDescription });
    expect(value(texts.facets)).toBe(facet);
  });

  it("FDS-UI-12.10, FDS-UI-12.11, SDS-UI-142, SDS-UI-151 loads once on open and again only on Refresh", async () => {
    let answer = () => json(404, {});
    const calls = await open(euromap77, () => answer());
    await screen.findByText(texts.noMachineDescription);
    expect(descriptionLoads(calls)).toHaveLength(1);

    answer = () => json(200, description);
    fireEvent.click(within(section()).getByRole("button", { name: texts.refresh }));

    expect(await screen.findByRole("heading", { level: 3, name: "IMM_Acme_12345" })).toBeTruthy();
    expect(descriptionLoads(calls)).toHaveLength(2);
  });

  it("FDS-UI-14.1, FDS-UI-12.12, SDS-UI-162, SDS-UI-164 shows the variables of the Interface itself as leaves without a component branch", async () => {
    await open();

    const tree = await within(section()).findByRole("tree", { name: "IMM_Acme_12345" });
    const leaf = within(tree).getByText("ActualCycleTime").closest<HTMLElement>("[role=treeitem]")!;
    expect(leaf.getAttribute("aria-level")).toBe("1");
    expect(within(leaf).getByText("Double")).toBeTruthy();
    expect(within(leaf).getByRole("button", { name: texts.createTag })).toBeTruthy();
    expect(within(tree).queryByRole("treeitem", { name: "IMM_Acme_12345" })).toBeNull();
  });

  it("FDS-UI-12.12, FDS-UI-14.1, SDS-UI-162, SDS-UI-164 shows component, nested component, and name branches after expanding", async () => {
    await open();

    const tree = await within(section()).findByRole("tree", { name: "IMM_Acme_12345" });
    await expandPath(tree, ["InjectionUnit_1", "TemperatureZone_1", "Temperature"]);

    const leaf = within(tree).getByText("Actual").closest<HTMLElement>("[role=treeitem]")!;
    expect(leaf.getAttribute("aria-level")).toBe("4");
    expect(within(leaf).getByText("Structure")).toBeTruthy();
    expect(within(tree).queryByText("Temperature/Actual")).toBeNull();
  });

  it("FDS-UI-14.3, SDS-UI-158 offers Create tag only once the device is loaded, so the name starts with the device name", async () => {
    let answerDevice: (response: Response) => void = () => {};
    const body = JSON.stringify(description);
    stubFetch((call) => {
      if (call.url === `/api/devices/${deviceId}`) {
        return new Promise<Response>((resolve) => {
          answerDevice = resolve;
        });
      }
      if (call.url === "/api/devices") {
        return json(200, [device]);
      }
      return Object.assign(json(200, description), { text: () => Promise.resolve(body) });
    });
    const router = renderAt(`/devices/${deviceId}`);
    // The Machine description body is a resolved promise, so act drains its whole answer before it returns.
    await act(async () => {});
    expect(screen.queryAllByRole("button", { name: texts.createTag })).toHaveLength(0);

    await act(async () => answerDevice(json(200, device)));
    const machine = await screen.findByRole("tree", { name: "IMM_Acme_12345" });
    fireEvent.click(within(machine).getAllByRole("button", { name: texts.createTag })[0]);

    await screen.findByRole("heading", { level: 1, name: texts.tagNew });
    expect(router.state.location.state).toMatchObject({ name: "Press 1.IMM_Acme_12345.ActualCycleTime" });
  });

  it("FDS-UI-14.2, FDS-UI-14.3, FDS-UI-14.4, SDS-UI-156, SDS-UI-157, SDS-UI-164 Create tag at a nested leaf opens the new tag form filled from the variable", async () => {
    stubRoutes({
      [deviceRoute]: () => json(200, device),
      [descriptionRoute]: () => json(200, description),
      "GET /api/devices": () => json(200, [device]),
    });
    const router = renderAt(`/devices/${deviceId}`);
    await screen.findByRole("heading", { level: 1, name: device.name });
    const tree = await screen.findByRole("tree", { name: "IMM_Acme_12345" });
    await expandPath(tree, ["InjectionUnit_1", "TemperatureZone_1", "Temperature"]);
    const leaf = within(tree).getByText("Actual").closest<HTMLElement>("[role=treeitem]")!;

    fireEvent.click(within(leaf).getByRole("button", { name: texts.createTag }));

    await screen.findByRole("heading", { level: 1, name: texts.tagNew });
    expect(router.state.location.pathname).toBe("/tags/new");
    expect(router.state.location.state).toEqual({
      deviceId,
      name: "Press 1.InjectionUnit_1.TemperatureZone_1.Temperature.Actual",
      address: "imm=IMM_Acme_12345/ns#InjectionUnit_1/TemperatureZone_1/Temperature/Actual",
      dataType: 8,
    });
    await waitFor(() => expect(screen.getByRole("combobox", { name: texts.tagItems.deviceId }).textContent).toBe("Press 1"));
    expect((screen.getByLabelText(texts.tagItems.name) as HTMLInputElement).value).toBe(
      "Press 1.InjectionUnit_1.TemperatureZone_1.Temperature.Actual",
    );
    expect(screen.getByRole("combobox", { name: texts.tagItems.dataType }).textContent).toBe("Json");
  });
});
