import type { MachineInterface, MachineVariable } from "../api/mouldingApi";
import { texts } from "../texts";

/** One variable in a section with its label. */
export interface SectionField {
  label: string;
  variable: MachineVariable;
}

/** One section of the faceplate. The identification has no fields, only its place in the order. */
export interface FaceplateSection {
  title: string;
  /** Whether the section takes the full width. */
  wide?: boolean;
  fields: readonly SectionField[];
}

interface SectionRule {
  title: string;
  /** Exact variable names, shown in this order, labelled with their last element. */
  names?: readonly string[];
  /** Prefixes of the other variables, labelled with the remainder. */
  prefixes?: readonly string[];
  /** Remainders shown first, in this order. */
  first?: readonly string[];
}

const jobFields = [
  "JobName",
  "JobDescription",
  "CustomerName",
  "ProductName",
  "ProductDescription",
  "Material",
  "MouldId",
  "NumCavities",
  "NominalParts",
  "NominalBoxParts",
  "ExpectedCycleTime",
  "ProductionDatasetName",
  "ProductionDatasetDescription",
  "ContinueAtJobEnd",
];

// SDS-MLD-59 — Sections in display order with their names and prefixes
const sectionRules: readonly SectionRule[] = [
  {
    title: texts.faceplateSections.status,
    names: [
      "MachineStatus/MachineMode",
      "Jobs/ActiveJobValues/JobStatus",
      "MachineMESStatus/ProductionControl/ProductionStatus",
      "MachineStatus/IsPresent",
      "MachineMESStatus/ProductionControl/AutomaticRunEnabled",
      "MachineMESStatus/ProductionControl/ProductionReleasedByMES",
    ],
  },
  {
    title: texts.faceplateSections.jobCounters,
    prefixes: ["Jobs/ActiveJobValues/"],
    first: [
      "JobCycleCounter",
      "LastCycleTime",
      "JobPartsCounter",
      "JobGoodPartsCounter",
      "JobBadPartsCounter",
      "JobTestSamplesCounter",
      "CurrentLotName",
    ],
  },
  { title: texts.faceplateSections.activeJob, prefixes: ["Jobs/ActiveJob/"], first: jobFields },
  { title: texts.faceplateSections.jobInPreparation, prefixes: ["Jobs/JobInPreparation/"], first: jobFields },
  { title: texts.faceplateSections.messages, prefixes: ["MachineMESStatus/"], first: ["StandstillReasonId"] },
  { title: texts.faceplateSections.users, prefixes: ["MachineStatus/Users/"] },
  { title: texts.faceplateSections.identification },
  {
    title: texts.faceplateSections.configuration,
    prefixes: ["MachineConfiguration/", "MachineMESConfiguration/"],
  },
  { title: texts.faceplateSections.otherData, prefixes: [""] },
];

/** Position of a label in the first labels, or after all of them. */
const rank = (first: readonly string[], label: string) => {
  const index = first.indexOf(label);
  return index < 0 ? first.length : index;
};

/** Sections of the Interface's variables in display order, without empty ones except the identification. */
// SDS-MLD-58 — Each variable in the first matching section
export function buildSections(machine: MachineInterface): FaceplateSection[] {
  const identified = new Set(Object.keys(machine.identification).map((name) => `machineinformation/${name.toLowerCase()}`));
  const own: MachineVariable[] = [];
  const components = new Map<string, SectionField[]>();
  for (const variable of machine.variables ?? []) {
    if (variable.component !== machine.name) {
      // SDS-MLD-61 — One section per other component
      const fields = components.get(variable.component) ?? [];
      fields.push({ label: variable.name, variable });
      components.set(variable.component, fields);
    } else if (!identified.has(variable.name.toLowerCase())) {
      // SDS-MLD-62 — Identification values are not repeated
      own.push(variable);
    }
  }

  // SDS-MLD-59 — Exact names go before the prefixes of any section
  const named = new Set(sectionRules.flatMap((rule) => rule.names ?? []));
  const placed = new Set<MachineVariable>();
  const sections = sectionRules.map((rule): FaceplateSection => {
    const fields: SectionField[] = [];
    // SDS-MLD-60 — Last name element as label
    for (const name of rule.names ?? []) {
      const variable = own.find((item) => item.name === name);
      if (variable) {
        fields.push({ label: name.slice(name.lastIndexOf("/") + 1), variable });
      }
    }
    for (const prefix of rule.prefixes ?? []) {
      for (const variable of own) {
        if (variable.name.startsWith(prefix) && !named.has(variable.name) && !placed.has(variable)) {
          placed.add(variable);
          // SDS-MLD-60 — Remainder as label
          fields.push({ label: variable.name.slice(prefix.length), variable });
        }
      }
    }
    const first = rule.first;
    if (first) {
      fields.sort((a, b) => rank(first, a.label) - rank(first, b.label));
    }
    return { title: rule.title, wide: rule.names !== undefined, fields };
  });

  return [...sections, ...[...components].map(([title, fields]) => ({ title, fields }))].filter(
    (section) => section.fields.length > 0 || section.title === texts.faceplateSections.identification,
  );
}
