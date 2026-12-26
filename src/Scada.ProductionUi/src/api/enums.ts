// SDS-JOB-68 — Job send state names by integer value
export const jobSendStateNames: Readonly<Record<number, string>> = {
  0: "Not sent",
  1: "Sent",
  2: "Send failed",
};

// SDS-MLD-64 — OPC 40083 value texts, index is the value
export const euromapEnumTexts: Readonly<Record<string, readonly string[]>> = {
  "MachineStatus/MachineMode": ["Other", "Automatic", "Semi-automatic", "Manual", "Setup", "Sleep"],
  "Jobs/ActiveJobValues/JobStatus": [
    "Other",
    "Transferred, assigned",
    "Set-up active",
    "Set-up interrupted",
    "Set-up finished",
    "Start-up active",
    "Job in production",
    "Job interrupted",
    "Job finished",
    "Tear-down active",
    "Tear-down interrupted",
    "Tear-down finished",
  ],
  "MachineMESStatus/ProductionControl/ProductionStatus": [
    "Other",
    "No production",
    "Start-up",
    "Ready for production",
    "Production",
    "Dry run",
  ],
};

/** Number and name of a published enumeration value, or undefined for any other value. */
// SDS-MLD-66 — Members value and name, or a plain number
export function enumOf(value: unknown): { number: number; name: string | undefined } | undefined {
  if (typeof value === "number") {
    return { number: value, name: undefined };
  }
  if (typeof value === "object" && value !== null && "value" in value && typeof value.value === "number") {
    return { number: value.value, name: "name" in value && typeof value.name === "string" ? value.name : undefined };
  }
  return undefined;
}
