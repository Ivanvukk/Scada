import { describe, expect, it } from "vitest";
import { buildSections } from "./faceplateSections";

const machine = (names: string[], identification: Record<string, unknown> = {}) => ({
  name: "IMM_1",
  identification,
  variables: names.map((name) => ({ component: "IMM_1", name, address: name, dataType: "String" })),
});
const shown = (names: string[], identification?: Record<string, unknown>) =>
  buildSections(machine(names, identification)).map((section) => [section.title, section.fields.map((field) => field.label)]);

describe("buildSections", () => {
  it("FDS-MLD-10.1, FDS-MLD-10.2, FDS-MLD-10.3, FDS-MLD-10.4, FDS-MLD-10.5, FDS-MLD-10.6, FDS-MLD-10.7, FDS-MLD-10.8, FDS-MLD-10.9, FDS-MLD-10.10, SDS-MLD-58, SDS-MLD-59, SDS-MLD-60, SDS-MLD-68 puts each variable in one section in display order", () => {
    expect(
      shown([
        "Unknown/Value",
        "MachineStatus/Users/User_1/Name",
        "MachineStatus/IsPresent",
        "MachineStatus/MachineMode",
        "MachineMESConfiguration/StandstillReasons",
        "MachineConfiguration/LocationName",
        "MachineMESStatus/MESMessage/Id",
        "MachineMESStatus/StandstillReasonId",
        "MachineMESStatus/ProductionControl/ProductionReleasedByMES",
        "MachineMESStatus/ProductionControl/AutomaticRunEnabled",
        "MachineMESStatus/ProductionControl/ProductionStatus",
        "Jobs/JobInPreparation/MouldId",
        "Jobs/JobInPreparation/JobName",
        "Jobs/ActiveJob/Extra",
        "Jobs/ActiveJob/JobName",
        "Jobs/ActiveJobValues/JobPartsCounter",
        "Jobs/ActiveJobValues/JobCycleCounter",
        "Jobs/ActiveJobValues/JobStatus",
      ]),
    ).toEqual([
      ["Status", ["MachineMode", "JobStatus", "ProductionStatus", "IsPresent", "AutomaticRunEnabled", "ProductionReleasedByMES"]],
      ["Job counters", ["JobCycleCounter", "JobPartsCounter"]],
      ["Active job", ["JobName", "Extra"]],
      ["Job in preparation", ["JobName", "MouldId"]],
      ["Messages", ["StandstillReasonId", "MESMessage/Id"]],
      ["Users", ["User_1/Name"]],
      ["Identification", []],
      ["Configuration", ["LocationName", "StandstillReasons"]],
      ["Other data", ["Unknown/Value"]],
    ]);
  });

  it("FDS-MLD-10.11, SDS-MLD-61, SDS-MLD-68 shows other components in sections of their own after the others", () => {
    const content = machine(["Unknown/Value"]);
    content.variables.unshift({ component: "Mould_1", name: "Id", address: "x", dataType: "String" });

    expect(buildSections(content).map((section) => section.title)).toEqual(["Identification", "Other data", "Mould_1"]);
  });

  it("FDS-MLD-10.12, FDS-MLD-10.13, SDS-MLD-62, SDS-MLD-68 leaves out repeated identification values and empty sections", () => {
    expect(
      shown(["MachineInformation/ControllerName", "MachineInformation/Extra"], { controllerName: "TwinCAT 3" }),
    ).toEqual([
      ["Identification", []],
      ["Other data", ["MachineInformation/Extra"]],
    ]);
  });
});
